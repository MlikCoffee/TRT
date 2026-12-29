using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NXOpen;
using NXOpen.CAM;
using CamOperation = NXOpen.CAM.Operation;
using IOPath = System.IO.Path;

namespace TRT;

/// <summary>
/// 生产 v3（NX 风格进退刀）端到端验收（仅测试命令 --test-v3，对副本运行）：
///   A. 选两条 110 边 → OpCreate（默认写 TRT_PLAN_VERSION=3 + 19 个新属性）
///      → 校验属性 / 默认 v3 刀轨长度 → 保存 → 关闭 → 重开 → 再生成。
///   B. 用工序属性覆盖轨迹/进退刀设置，在 NX 内逐个验证：
///      封闭 Helix、封闭沿形状斜进刀、封闭插削+抬刀、开放线性+线性退刀、开放圆弧 60°/R5mm、开放无进刀。
/// 注意：会保存/关闭部件，只对副本跑。
/// </summary>
internal static class V3Test
{
    private const double LengthTol = 0.05;
    private const double CoordTol = 0.01;

    public static void Run(string? partPath)
    {
        var report = new List<string>();
        Action<string> log = s =>
        {
            Console.WriteLine(s);
            report.Add(s);
        };

        string? reportPath = null;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath))
            {
                log("用法: TRT.exe --test-v3 <副本.prt>");
                return;
            }
            partPath = partPath!.Trim('"');
            string fileName = IOPath.GetFileName(partPath);
            if (string.Equals(fileName, "Test1_ui.prt", StringComparison.OrdinalIgnoreCase))
            {
                log("[失败] 请使用测试件副本（不要直接对 Test1_ui.prt 跑 --test-v3；本命令会保存/关闭部件）。");
                return;
            }
            reportPath = IOPath.Combine(IOPath.GetDirectoryName(partPath) ?? ".", "v3test_result.txt");

            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;

            log("=== 打开测试副本 ===");
            log("  路径: " + partPath);
            Part? w = null;
            try
            {
                foreach (TaggedObject o in s.Parts.ToArray())
                {
                    if (o is Part p && string.Equals(p.Name, IOPath.GetFileNameWithoutExtension(partPath), StringComparison.OrdinalIgnoreCase))
                    {
                        w = p;
                        break;
                    }
                }
            }
            catch { }
            if (w == null) w = (Part)s.Parts.OpenBaseDisplay(partPath, out _);
            s.Parts.SetWork(w);
            log("  已打开: " + w.Name);

            CAMSetup? setup = w.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); return; }

            var beforeOps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
                if (o is CamOperation op) beforeOps.Add(op.Name);
            var beforeGeom = new List<string>();
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
                if (o is FeatureGeometry fg) beforeGeom.Add(fg.Name);
            log("  创建前: 工序数=" + beforeOps.Count + "，几何组=[" + string.Join(", ", beforeGeom) + "]");

            // ---- 两条 110 测试边（与 --test-v1 / --test-v15 相同） ----
            Edge? e1 = null, e2 = null;
            foreach (TaggedObject bo in w.Bodies.ToArray())
            {
                if (bo is not Body b) continue;
                foreach (Edge e in b.GetEdges())
                {
                    double len;
                    try { len = e.GetLength(); } catch { continue; }
                    if (Math.Abs(len - 110.0) > 0.02) continue;
                    Point3d v1, v2;
                    e.GetVertices(out v1, out v2);
                    if (e1 == null && Near(v1.X, 105) && Near(v1.Y, 105) && Near(v2.X, 105) && Near(v2.Y, -5))
                    {
                        e1 = e;
                    }
                    if (e2 == null && Near(v1.X, -5) && Near(v1.Y, 105) && Near(v2.X, -5) && Near(v2.Y, -5))
                    {
                        e2 = e;
                    }
                }
            }
            if (e1 == null || e2 == null)
            {
                log("[失败] 没找到两条 110 测试边（105,105→105,-5 与 -5,105→-5,-5）");
                return;
            }
            log("  选中: #" + e1.Tag + " 长 " + F(e1.GetLength()) + "， #"
                + e2.Tag + " 长 " + F(e2.GetLength()) + "；沿用 WORKPIECE 已有部件几何，不传 bodyTag。");

            // 默认 v3（开放圆弧 R=50%*D12=6mm、弧角 90°、高度 3mm，封闭螺旋默认无关；退刀=与进刀相同）：
            //   每条路径：PosRapid 7 + Plunge 3 + 进刀弧 3π + Cut 110 + 退刀弧 3π + Retract 10
            //   两路径间 Rapid Link：c0 退刀抬刀点 (111,-11,10) → c1 进刀上方 (1,111,10)，距离 sqrt(110²+122²)
            double expectedV3 = 2.0 * (7.0 + 3.0 + 6.0 * Math.PI + 110.0 + 10.0)
                + Math.Sqrt(110.0 * 110.0 + 122.0 * 122.0);

            var st = new ToolpathSettings
            {
                OperationName = "TRT_V3_TEST",
                OperationType = "全功能加工",
                ProcessType = "铣削",
                ToolName = "D12",
                CutPattern = "轮廓",
                StepoverType = "恒定",
                Stepover = 70m,
                ZMode = "绝对",
                ZValues = "0",
                Z0 = 0m,
                ZStep = 1m,
                ZCount = 1,
                FeedRate = 1000m,
                SpindleRpm = 3000m,
                SafeClearance = 10m,
                PlungeFeed = 0m,
                LeadFeed = 0m
                // 新 v3 字段用 ToolpathSettings 默认值：螺旋/圆弧/90/TOOL_PERCENT/15/3/前一层/50/TOOL_PERCENT/90/5/MM/与进刀相同/与退刀相同/5/MM/50/TOOL_PERCENT/90
            };

            log("=== A. OpCreate.OnPart（选边→属性快照→工序→默认 v3 生成） ===");
            bool ok = OpCreate.OnPart(s, w, "TRT", "FULL-FEATURED_MACHINING", "TRT_V3_TEST", "D12",
                st, default, log, trajectoryTags: new[] { e1.Tag, e2.Tag });
            if (!ok)
            {
                log("[失败] OpCreate 返回 false: " + OpCreate.LastFailure);
                return;
            }

            CamOperation? newOp = null;
            foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
            {
                if (o is CamOperation op && !beforeOps.Contains(op.Name) && op.Name.StartsWith("TRT_V3_TEST", StringComparison.OrdinalIgnoreCase))
                {
                    newOp = op;
                    break;
                }
            }
            if (newOp == null) { log("[失败] 找不到新建工序"); return; }
            string newOpName = newOp.Name;

            string parentGeom = "";
            try { parentGeom = newOp.ParentGeometry?.Name ?? ""; } catch { }
            double lenAfterCreate = newOp.GetToolpathLength();
            int planVersion = GetInt(newOp, "TRT_PLAN_VERSION");
            int trajCount = GetInt(newOp, "TRT_TRAJ_COUNT");
            string engClosed = GetString(newOp, "TRT_ENGAGE_CLOSED");
            string engOpen = GetString(newOp, "TRT_ENGAGE_OPEN");
            double helixDia = GetReal(newOp, "TRT_ENGAGE_HELIX_DIAMETER");
            string helixDiaUnit = GetString(newOp, "TRT_ENGAGE_HELIX_DIAMETER_UNIT");
            double rampAngle = GetReal(newOp, "TRT_ENGAGE_RAMP_ANGLE");
            double engHeight = GetReal(newOp, "TRT_ENGAGE_HEIGHT");
            string engHeightFrom = GetString(newOp, "TRT_ENGAGE_HEIGHT_FROM");
            double engArcRadius = GetReal(newOp, "TRT_ENGAGE_ARC_RADIUS");
            string engArcRadiusUnit = GetString(newOp, "TRT_ENGAGE_ARC_RADIUS_UNIT");
            double engArcAngle = GetReal(newOp, "TRT_ENGAGE_ARC_ANGLE");
            double engLeadLen = GetReal(newOp, "TRT_ENGAGE_LEAD_LENGTH");
            string engLeadLenUnit = GetString(newOp, "TRT_ENGAGE_LEAD_LENGTH_UNIT");
            string retractType = GetString(newOp, "TRT_RETRACT_TYPE");
            string retractFinalType = GetString(newOp, "TRT_RETRACT_FINAL_TYPE");
            double retractLen = GetReal(newOp, "TRT_RETRACT_LENGTH");
            string retractLenUnit = GetString(newOp, "TRT_RETRACT_LENGTH_UNIT");
            double retractArcRadius = GetReal(newOp, "TRT_RETRACT_ARC_RADIUS");
            string retractArcUnit = GetString(newOp, "TRT_RETRACT_ARC_RADIUS_UNIT");
            double retractArcAngle = GetReal(newOp, "TRT_RETRACT_ARC_ANGLE");

            var afterGeom = new List<string>();
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
                if (o is FeatureGeometry fg) afterGeom.Add(fg.Name);
            var newGeom = afterGeom.Where(n => !beforeGeom.Contains(n)).ToList();

            log("=== 校验创建结果（A） ===");
            log("  工序=" + newOp.Name + "，类型=" + newOp.GetType().Name + "，父几何组=" + parentGeom);
            log("  刀轨长度=" + F(lenAfterCreate) + "（预期 " + F(expectedV3) + "）");
            log("  TRT_PLAN_VERSION=" + planVersion + "，TRT_TRAJ_COUNT=" + trajCount
                + "，TRT_ENGAGE_CLOSED=" + engClosed + "，TRT_ENGAGE_OPEN=" + engOpen);
            log("  HELIX_DIAMETER=" + F(helixDia) + "/" + helixDiaUnit + "，RAMP_ANGLE=" + F(rampAngle)
                + "，HEIGHT=" + F(engHeight) + "，HEIGHT_FROM=" + engHeightFrom);
            log("  ARC_RADIUS=" + F(engArcRadius) + "/" + engArcRadiusUnit + "，ARC_ANGLE=" + F(engArcAngle)
                + "，LEAD_LENGTH=" + F(engLeadLen) + "/" + engLeadLenUnit);
            log("  RETRACT_TYPE=" + retractType + "，FINAL_TYPE=" + retractFinalType
                + "，LENGTH=" + F(retractLen) + "/" + retractLenUnit
                + "，ARC=" + F(retractArcRadius) + "/" + retractArcUnit + "，ARC_ANGLE=" + F(retractArcAngle));
            log("  几何组: 前=" + beforeGeom.Count + " 后=" + afterGeom.Count + " 新增=[" + string.Join(", ", newGeom) + "]");

            bool parentOk = parentGeom.IndexOf("WORKPIECE", StringComparison.OrdinalIgnoreCase) >= 0;
            bool geomOk = newGeom.Count == 0;
            bool versionOk = planVersion == 3;
            bool attrsOk = engClosed == "螺旋" && engOpen == "圆弧"
                && Near(helixDia, 90.0) && helixDiaUnit == "TOOL_PERCENT"
                && Near(rampAngle, 15.0) && Near(engHeight, 3.0) && engHeightFrom == "前一层"
                && Near(engArcRadius, 50.0) && engArcRadiusUnit == "TOOL_PERCENT" && Near(engArcAngle, 90.0)
                && Near(engLeadLen, 5.0) && engLeadLenUnit == "MM"
                && retractType == "与进刀相同" && retractFinalType == "与退刀相同"
                && Near(retractLen, 5.0) && retractLenUnit == "MM"
                && Near(retractArcRadius, 50.0) && retractArcUnit == "TOOL_PERCENT" && Near(retractArcAngle, 90.0);
            bool lenOk = Math.Abs(lenAfterCreate - expectedV3) <= LengthTol;
            bool createPass = parentOk && geomOk && versionOk && attrsOk && lenOk;
            log("  检查: 父组=WORKPIECE " + Mark(parentOk) + "；无新几何组 " + Mark(geomOk)
                + "；PLAN_VERSION=3 " + Mark(versionOk) + "；19 个新属性 " + Mark(attrsOk)
                + "；长度≈" + F(expectedV3) + " " + Mark(lenOk));

            log("=== 保存 ===");
            s.Parts.SaveAll(out bool modified, out PartSaveStatus saveStatus);
            log("  SaveAll: modified=" + modified + "，status=" + saveStatus);

            log("=== 关闭并重开 ===");
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
            w = (Part)s.Parts.OpenBaseDisplay(partPath, out _);
            s.Parts.SetWork(w);
            setup = w.CAMSetup;
            if (setup == null) { log("[失败] 重开后没有 CAMSetup"); return; }

            CamOperation? reopened = null;
            foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
            {
                if (o is CamOperation op && string.Equals(op.Name, newOpName, StringComparison.OrdinalIgnoreCase))
                {
                    reopened = op;
                    break;
                }
            }
            if (reopened == null) { log("[失败] 重开后找不到工序 " + newOpName); return; }

            int reopenVersion = GetInt(reopened, "TRT_PLAN_VERSION");
            double lengthReopen = reopened.GetToolpathLength();
            setup.GenerateToolPath(new CAMObject[] { reopened });
            double lengthRegen = reopened.GetToolpathLength();
            bool reopenOk = reopenVersion == 3
                && Math.Abs(lengthReopen - expectedV3) <= LengthTol
                && Math.Abs(lengthRegen - expectedV3) <= LengthTol;
            log("  重开后: TRT_PLAN_VERSION=" + reopenVersion + "；刀轨长度=" + F(lengthReopen)
                + "；再次 Generate 后=" + F(lengthRegen) + " " + Mark(reopenOk));

            // ---- B. 属性覆盖：v3 进退刀逐项验证 ----
            log("=== B. v3 进退刀逐项验证（属性覆盖轨迹） ===");
            const string closedSquare = "0,0;10,0;10,10;0,10;0,0";
            const string openLine = "0,0;10,0";
            double a15 = 15.0 * Math.PI / 180.0;
            double helixLen = 3.0 / Math.Sin(a15);
            double rampL = 3.0 / Math.Tan(a15);
            double ramp3d = Math.Sqrt(rampL * rampL + 9.0);
            double arc60 = 5.0 * Math.PI / 3.0;

            var cases = new (string name, string traj, string closed, string open, string retract, string final,
                double leadLen, double engArcR, string engArcUnit, double engArcAng, double height, double retLen,
                double retArcR, string retArcUnit, double retArcAng, double expected)[]
            {
                ("封闭 Helix（与进刀相同=螺旋退刀）", closedSquare, "螺旋", "圆弧", "与进刀相同", "与退刀相同",
                    5.0, 50.0, "TOOL_PERCENT", 90.0, 3.0, 5.0, 50.0, "TOOL_PERCENT", 90.0, 54.0 + 2.0 * helixLen),
                ("封闭 沿形状斜进刀", closedSquare, "沿形状斜进刀", "圆弧", "与进刀相同", "与退刀相同",
                    5.0, 50.0, "TOOL_PERCENT", 90.0, 3.0, 5.0, 50.0, "TOOL_PERCENT", 90.0, 54.0 - rampL + 2.0 * ramp3d),
                ("封闭 插削 + 退刀抬刀", closedSquare, "插削", "圆弧", "抬刀", "抬刀",
                    5.0, 50.0, "TOOL_PERCENT", 90.0, 3.0, 5.0, 50.0, "TOOL_PERCENT", 90.0, 60.0),
                ("开放 线性 + 线性退刀4mm", openLine, "螺旋", "线性", "线性", "与退刀相同",
                    5.0, 50.0, "TOOL_PERCENT", 90.0, 3.0, 4.0, 50.0, "TOOL_PERCENT", 90.0, 39.0),
                ("开放 圆弧 60° R5mm", openLine, "螺旋", "圆弧", "与进刀相同", "与退刀相同",
                    5.0, 5.0, "MM", 60.0, 2.0, 5.0, 50.0, "TOOL_PERCENT", 90.0, 30.0 + 2.0 * arc60),
                ("开放 无进刀", openLine, "螺旋", "无", "抬刀", "抬刀",
                    5.0, 50.0, "TOOL_PERCENT", 90.0, 3.0, 5.0, 50.0, "TOOL_PERCENT", 90.0, 30.0),
            };

            bool casesOk = true;
            foreach (var c in cases)
            {
                ApplyV3Defaults(reopened, c.traj);
                SetString(reopened, "TRT_ENGAGE_CLOSED", c.closed);
                SetString(reopened, "TRT_ENGAGE_OPEN", c.open);
                SetReal(reopened, "TRT_ENGAGE_LEAD_LENGTH", c.leadLen);
                SetReal(reopened, "TRT_ENGAGE_ARC_RADIUS", c.engArcR);
                SetString(reopened, "TRT_ENGAGE_ARC_RADIUS_UNIT", c.engArcUnit);
                SetReal(reopened, "TRT_ENGAGE_ARC_ANGLE", c.engArcAng);
                SetReal(reopened, "TRT_ENGAGE_HEIGHT", c.height);
                SetString(reopened, "TRT_RETRACT_TYPE", c.retract);
                SetString(reopened, "TRT_RETRACT_FINAL_TYPE", c.final);
                SetReal(reopened, "TRT_RETRACT_LENGTH", c.retLen);
                SetReal(reopened, "TRT_RETRACT_ARC_RADIUS", c.retArcR);
                SetString(reopened, "TRT_RETRACT_ARC_RADIUS_UNIT", c.retArcUnit);
                SetReal(reopened, "TRT_RETRACT_ARC_ANGLE", c.retArcAng);

                double len = double.NaN;
                try
                {
                    setup.GenerateToolPath(new CAMObject[] { reopened });
                    len = reopened.GetToolpathLength();
                }
                catch (Exception ex)
                {
                    Exception actual = ex.InnerException ?? ex;
                    log("  " + c.name + ": 生成异常 " + actual.GetType().Name + ": " + actual.Message);
                }
                bool pass = !double.IsNaN(len) && Math.Abs(len - c.expected) <= LengthTol;
                if (!pass) casesOk = false;
                log("  " + c.name + ": 长度=" + F(len) + "，预期=" + F(c.expected) + " " + Mark(pass));
            }

            // 附加探针：整数圈螺旋（1 圈）——确认 NX 对螺旋长度的计算在整数圈时是否与引擎公式一致
            {
                ApplyV3Defaults(reopened, closedSquare);
                double pitch = Math.PI * 10.8 * Math.Tan(a15);
                double hFull = pitch;   // turns = 1（当前层 0 + 9.09mm，<= safeZ 10）
                SetReal(reopened, "TRT_ENGAGE_HEIGHT", hFull);
                SetString(reopened, "TRT_ENGAGE_HEIGHT_FROM", "当前层");
                double helixFull = Math.Sqrt(Math.Pow(Math.PI * 10.8, 2.0) + pitch * pitch);
                double expectedFull = 2.0 * (10.0 - hFull) + 2.0 * helixFull + 40.0;
                double len = double.NaN;
                try
                {
                    setup.GenerateToolPath(new CAMObject[] { reopened });
                    len = reopened.GetToolpathLength();
                }
                catch (Exception ex)
                {
                    Exception actual = ex.InnerException ?? ex;
                    log("  封闭 Helix 1圈(探针): 生成异常 " + actual.GetType().Name + ": " + actual.Message);
                }
                bool pass = !double.IsNaN(len) && Math.Abs(len - expectedFull) <= LengthTol;
                if (!pass) casesOk = false;
                log("  封闭 Helix 1圈(探针): 长度=" + F(len) + "，预期=" + F(expectedFull) + " " + Mark(pass));
            }

            bool allPass = createPass && reopenOk && casesOk;
            log("=== 收尾保存与关闭 ===");
            if (allPass)
            {
                try
                {
                    ApplyV3Defaults(reopened, "105,105;105,-5");
                    SetInt(reopened, "TRT_TRAJ_COUNT", 2);
                    SetString(reopened, "TRT_TRAJ_1", "-5,105;-5,-5");
                    setup.GenerateToolPath(new CAMObject[] { reopened });
                    s.Parts.SaveAll(out bool modified2, out PartSaveStatus saveStatus2);
                    log("  再次 SaveAll: modified=" + modified2 + "，status=" + saveStatus2);
                }
                catch (Exception ex)
                {
                    log("  [警告] 再次保存失败: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
            try
            {
                s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
                log("  测试部件已关闭（失败时不保存中间状态）。");
            }
            catch (Exception ex)
            {
                log("  [警告] 关闭部件失败: " + ex.GetType().Name + ": " + ex.Message);
            }
            log("RESULT: " + (allPass ? "PASS" : "FAIL"));
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
        }
        finally
        {
            if (!string.IsNullOrEmpty(reportPath))
            {
                try { File.WriteAllText(reportPath!, string.Join(Environment.NewLine, report), new UTF8Encoding(false)); } catch { }
            }
        }
    }

    /// <summary>把新工序写成默认 v3 进退刀配置（正方形/单条轨迹 + 默认值），供各覆盖用例再改个别属性。</summary>
    private static void ApplyV3Defaults(CamOperation op, string traj0)
    {
        SetInt(op, "TRT_PLAN_VERSION", 3);
        SetInt(op, "TRT_TRAJ_COUNT", 1);
        SetString(op, "TRT_TRAJ_0", traj0);
        SetString(op, "TRT_Z_MODE", "ABS");
        SetString(op, "TRT_Z_VALUES", "0");
        SetString(op, "TRT_PATTERN", "轮廓");
        SetString(op, "TRT_STEPOVER_TYPE", "恒定");
        SetReal(op, "TRT_SAFE_CLEARANCE", 10.0);
        SetReal(op, "TRT_CUT_FEED", 0.0);
        SetReal(op, "TRT_PLUNGE_FEED", 0.0);
        SetReal(op, "TRT_LEAD_FEED", 0.0);
        SetString(op, "TRT_ENGAGE_CLOSED", "螺旋");
        SetString(op, "TRT_ENGAGE_OPEN", "圆弧");
        SetReal(op, "TRT_ENGAGE_HELIX_DIAMETER", 90.0);
        SetString(op, "TRT_ENGAGE_HELIX_DIAMETER_UNIT", "TOOL_PERCENT");
        SetReal(op, "TRT_ENGAGE_RAMP_ANGLE", 15.0);
        SetReal(op, "TRT_ENGAGE_HEIGHT", 3.0);
        SetString(op, "TRT_ENGAGE_HEIGHT_FROM", "前一层");
        SetReal(op, "TRT_ENGAGE_ARC_RADIUS", 50.0);
        SetString(op, "TRT_ENGAGE_ARC_RADIUS_UNIT", "TOOL_PERCENT");
        SetReal(op, "TRT_ENGAGE_ARC_ANGLE", 90.0);
        SetReal(op, "TRT_ENGAGE_LEAD_LENGTH", 5.0);
        SetString(op, "TRT_ENGAGE_LEAD_LENGTH_UNIT", "MM");
        SetString(op, "TRT_RETRACT_TYPE", "与进刀相同");
        SetString(op, "TRT_RETRACT_FINAL_TYPE", "与退刀相同");
        SetReal(op, "TRT_RETRACT_LENGTH", 5.0);
        SetString(op, "TRT_RETRACT_LENGTH_UNIT", "MM");
        SetReal(op, "TRT_RETRACT_ARC_RADIUS", 50.0);
        SetString(op, "TRT_RETRACT_ARC_RADIUS_UNIT", "TOOL_PERCENT");
        SetReal(op, "TRT_RETRACT_ARC_ANGLE", 90.0);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6;
    private static string Mark(bool ok) => ok ? "OK" : "FAIL";
    private static string F(double v) => double.IsNaN(v) ? "NaN" : v.ToString("0.####", CultureInfo.InvariantCulture);

#pragma warning disable CS0618
    private static string GetString(CamOperation op, string name)
    {
        try { return op.GetStringAttribute(name) ?? ""; } catch { return ""; }
    }

    private static int GetInt(CamOperation op, string name)
    {
        try { return op.GetIntegerAttribute(name); } catch { return -1; }
    }

    private static double GetReal(CamOperation op, string name)
    {
        try { return op.GetRealAttribute(name); } catch { return double.NaN; }
    }

    private static void SetInt(CamOperation op, string name, int value)
    {
        try { op.SetAttribute(name, value); } catch { }
    }

    private static void SetString(CamOperation op, string name, string value)
    {
        try { op.SetAttribute(name, value); } catch { }
    }

    private static void SetReal(CamOperation op, string name, double value)
    {
        try { op.SetAttribute(name, value); } catch { }
    }
#pragma warning restore CS0618
}
