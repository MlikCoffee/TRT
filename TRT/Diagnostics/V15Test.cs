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
/// 生产 v1.5 端到端验收（仅测试命令 --test-v15，对副本运行）：
///   A. 选两条 110 边 → OpCreate（默认写 TRT_PLAN_VERSION=2）→ 校验新属性 / 安全进退刀长度
///      → 保存 → 关闭 → 重开 → 再生成。
///   B. 同一工序显式切 TRT_PLAN_VERSION=1 → 回归 v1 长度 375.563491861。
///   C. 用工序属性覆盖轨迹，在 NX 里逐个验证 Helix / Ramp / Plunge / Arc / Linear 进退刀长度。
///
/// 注意：保存/关闭/重开会调用 CloseAll，只能在专用测试 NX 会话里跑，不能对正在编辑的 NX 用。
/// </summary>
internal static class V15Test
{
    private const double V1ExpectedLength = 375.563491861;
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
                log("用法: TRT.exe --test-v15 <副本.prt>");
                return;
            }
            partPath = partPath!.Trim('"');
            string fileName = IOPath.GetFileName(partPath);
            if (string.Equals(fileName, "Test1_ui.prt", StringComparison.OrdinalIgnoreCase))
            {
                log("[失败] 请使用测试件副本（不要直接对 Test1_ui.prt 跑 --test-v15；本命令会保存/关闭部件）。");
                return;
            }
            reportPath = IOPath.Combine(IOPath.GetDirectoryName(partPath) ?? ".", "v15test_result.txt");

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

            // ---- 找两条 110 测试边（与 --test-v1 相同） ----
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

            // 预期长度（开放曲线，OpenEntry=圆弧 90° R5，单层 Z=0，安全高度 10）：
            //   2 × (Plunge 10 + Arc 7.85398 + Cut 110 + Retract 10) + Rapid Link sqrt(105²+115²)
            double arcLen = Math.PI * 5.0 / 2.0;
            double rapidLink = Math.Sqrt(105.0 * 105.0 + 115.0 * 115.0);
            double expectedV2 = 2.0 * (10.0 + arcLen + 110.0 + 10.0) + rapidLink;

            var st = new ToolpathSettings
            {
                OperationName = "TRT_V15_TEST",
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
                ClosedEntry = "螺旋",
                OpenEntry = "圆弧",
                FeedRate = 1000m,
                SpindleRpm = 3000m,
                SafeClearance = 10m,
                HelixRadius = 5m,
                HelixPitch = 5m,
                RampAngleDeg = 30m,
                ArcRadius = 5m,
                LeadInLength = 5m,
                PlungeFeed = 0m,
                LeadFeed = 0m
            };

            log("=== A. OpCreate.OnPart（选边→属性快照→工序→默认 v1.5 生成） ===");
            bool ok = OpCreate.OnPart(s, w, "TRT", "FULL-FEATURED_MACHINING", "TRT_V15_TEST", "D12",
                st, default, log, trajectoryTags: new[] { e1.Tag, e2.Tag });
            if (!ok)
            {
                log("[失败] OpCreate 返回 false: " + OpCreate.LastFailure);
                return;
            }

            CamOperation? newOp = null;
            foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
            {
                if (o is CamOperation op && !beforeOps.Contains(op.Name) && op.Name.StartsWith("TRT_V15_TEST", StringComparison.OrdinalIgnoreCase))
                {
                    newOp = op;
                    break;
                }
            }
            if (newOp == null) { log("[失败] 找不到新建工序"); return; }
            string newOpName = newOp.Name;

            string parentGeom = "";
            try { parentGeom = newOp.ParentGeometry?.Name ?? ""; } catch { }
            double lenAfterCreateV3 = newOp.GetToolpathLength();
            int planVersion = GetInt(newOp, "TRT_PLAN_VERSION");
            int trajCount = GetInt(newOp, "TRT_TRAJ_COUNT");
            string closedEntry = GetString(newOp, "TRT_CLOSED_ENTRY");
            string openEntry = GetString(newOp, "TRT_OPEN_ENTRY");
            double safeClearance = GetReal(newOp, "TRT_SAFE_CLEARANCE");
            double helixRadius = GetReal(newOp, "TRT_HELIX_RADIUS");
            double helixPitch = GetReal(newOp, "TRT_HELIX_PITCH");
            double rampAngle = GetReal(newOp, "TRT_RAMP_ANGLE");
            double arcRadius = GetReal(newOp, "TRT_ARC_RADIUS");
            double leadInLength = GetReal(newOp, "TRT_LEAD_IN_LENGTH");
            double cutFeed = GetReal(newOp, "TRT_CUT_FEED");
            double plungeFeed = GetReal(newOp, "TRT_PLUNGE_FEED");
            double leadFeed = GetReal(newOp, "TRT_LEAD_FEED");
            string engClosed = GetString(newOp, "TRT_ENGAGE_CLOSED");
            string engOpen = GetString(newOp, "TRT_ENGAGE_OPEN");
            double engHeight = GetReal(newOp, "TRT_ENGAGE_HEIGHT");
            string engHeightFrom = GetString(newOp, "TRT_ENGAGE_HEIGHT_FROM");
            string retractType = GetString(newOp, "TRT_RETRACT_TYPE");

            // 本命令保持 v1.5 旧（SchemaVersion=2）行为回归：新建工序默认 v3，
            // 这里显式切回 TRT_PLAN_VERSION=2 + 旧 v1.5 参数，再生成得到 expectedV2。
            SetInt(newOp, "TRT_PLAN_VERSION", 2);
            SetString(newOp, "TRT_CLOSED_ENTRY", "螺旋");
            SetString(newOp, "TRT_OPEN_ENTRY", "圆弧");
            SetReal(newOp, "TRT_SAFE_CLEARANCE", 10.0);
            SetReal(newOp, "TRT_HELIX_RADIUS", 5.0);
            SetReal(newOp, "TRT_HELIX_PITCH", 5.0);
            SetReal(newOp, "TRT_RAMP_ANGLE", 30.0);
            SetReal(newOp, "TRT_ARC_RADIUS", 5.0);
            SetReal(newOp, "TRT_LEAD_IN_LENGTH", 5.0);
            SetReal(newOp, "TRT_CUT_FEED", 1000.0);
            SetReal(newOp, "TRT_PLUNGE_FEED", 0.0);
            SetReal(newOp, "TRT_LEAD_FEED", 0.0);
            setup.GenerateToolPath(new CAMObject[] { newOp });
            double lenAfterCreate = newOp.GetToolpathLength();

            var afterGeom = new List<string>();
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
                if (o is FeatureGeometry fg) afterGeom.Add(fg.Name);
            var newGeom = afterGeom.Where(n => !beforeGeom.Contains(n)).ToList();

            log("=== 校验创建结果（A） ===");
            log("  工序=" + newOp.Name + "，类型=" + newOp.GetType().Name + "，父几何组=" + parentGeom);
            log("  新建默认 v3 刀轨长度=" + F(lenAfterCreateV3) + "（v3 默认，仅记录）");
            log("  强制 TRT_PLAN_VERSION=2 后刀轨长度=" + F(lenAfterCreate) + "（预期 " + F(expectedV2) + "）");
            log("  新建时 TRT_PLAN_VERSION=" + planVersion + "，TRT_TRAJ_COUNT=" + trajCount
                + "，TRT_CLOSED_ENTRY=" + closedEntry + "，TRT_OPEN_ENTRY=" + openEntry);
            log("  v3 新属性: TRT_ENGAGE_CLOSED=" + engClosed + "，TRT_ENGAGE_OPEN=" + engOpen
                + "，TRT_ENGAGE_HEIGHT=" + F(engHeight) + "，TRT_ENGAGE_HEIGHT_FROM=" + engHeightFrom
                + "，TRT_RETRACT_TYPE=" + retractType);
            log("  TRT_SAFE_CLEARANCE=" + F(safeClearance) + "，TRT_HELIX_RADIUS=" + F(helixRadius)
                + "，TRT_HELIX_PITCH=" + F(helixPitch) + "，TRT_RAMP_ANGLE=" + F(rampAngle)
                + "，TRT_ARC_RADIUS=" + F(arcRadius) + "，TRT_LEAD_IN_LENGTH=" + F(leadInLength));
            log("  TRT_CUT_FEED=" + F(cutFeed) + "，TRT_PLUNGE_FEED=" + F(plungeFeed) + "，TRT_LEAD_FEED=" + F(leadFeed));
            log("  几何组: 前=" + beforeGeom.Count + " 后=" + afterGeom.Count + " 新增=[" + string.Join(", ", newGeom) + "]");

            bool parentOk = parentGeom.IndexOf("WORKPIECE", StringComparison.OrdinalIgnoreCase) >= 0;
            bool geomOk = newGeom.Count == 0;
            bool versionOk = planVersion == 3;
            bool v3AttrsOk = engClosed == "螺旋" && engOpen == "圆弧" && Near(engHeight, 3.0)
                && engHeightFrom == "前一层" && retractType == "与进刀相同";
            bool entryOk = closedEntry == "螺旋" && openEntry == "圆弧";
            bool paramsOk = Near(safeClearance, 10.0) && Near(helixRadius, 5.0) && Near(helixPitch, 5.0)
                && Near(rampAngle, 30.0) && Near(arcRadius, 5.0) && Near(leadInLength, 5.0)
                && Near(cutFeed, 1000.0) && Near(plungeFeed, 0.0) && Near(leadFeed, 0.0);
            bool lenOk = Math.Abs(lenAfterCreate - expectedV2) <= LengthTol;
            bool createPass = parentOk && geomOk && versionOk && v3AttrsOk && entryOk && paramsOk && lenOk;
            log("  检查: 父组=WORKPIECE " + Mark(parentOk) + "；无新几何组 " + Mark(geomOk)
                + "；新建 PLAN_VERSION=3 " + Mark(versionOk) + "；v3 新属性默认 " + Mark(v3AttrsOk)
                + "；旧进退刀属性 " + Mark(entryOk)
                + "；参数属性 " + Mark(paramsOk) + "；长度≈" + F(expectedV2) + " " + Mark(lenOk));

            // ---- 保存 → 关闭 → 重开 → 再生成 ----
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
            bool reopenOk = reopenVersion == 2
                && Math.Abs(lengthReopen - expectedV2) <= LengthTol
                && Math.Abs(lengthRegen - expectedV2) <= LengthTol;
            log("  重开后: TRT_PLAN_VERSION=" + reopenVersion + "；刀轨长度=" + F(lengthReopen)
                + "；再次 Generate 后=" + F(lengthRegen) + " " + Mark(reopenOk));

            // ---- B. 显式切回 v1：旧行为回归 ----
            log("=== B. v1 兼容（TRT_PLAN_VERSION=1） ===");
            SetInt(reopened, "TRT_PLAN_VERSION", 1);
            setup.GenerateToolPath(new CAMObject[] { reopened });
            double lengthV1 = reopened.GetToolpathLength();
            bool v1Ok = Math.Abs(lengthV1 - V1ExpectedLength) <= 0.001;
            log("  TRT_PLAN_VERSION=1 后刀轨长度=" + F(lengthV1) + "（预期 " + F(V1ExpectedLength) + "）" + Mark(v1Ok));

            SetInt(reopened, "TRT_PLAN_VERSION", 2);
            setup.GenerateToolPath(new CAMObject[] { reopened });
            double lengthBackV2 = reopened.GetToolpathLength();
            bool backV2Ok = Math.Abs(lengthBackV2 - expectedV2) <= LengthTol;
            log("  切回 TRT_PLAN_VERSION=2 后刀轨长度=" + F(lengthBackV2) + Mk2(backV2Ok, expectedV2));

            // ---- C. 工序属性覆盖：NX 内逐个验证 5 种进退刀 ----
            log("=== C. 进退刀逐项验证（属性覆盖轨迹） ===");
            string closedSquare = "0,0;10,0;10,10;0,10;0,0";
            string openPolyline = "0,0;10,0;10,10;0,10";
            double helixLen = 2.0 * Math.Sqrt(Math.Pow(2.0 * Math.PI * 5.0, 2) + 25.0); // 圈数 10/5=2
            double rampLen = 10.0 / Math.Sin(30.0 * Math.PI / 180.0);                  // 斜边长 20
            var cases = new (string name, string traj, string closedEntry, string openEntry, double expected)[]
            {
                ("封闭 Helix", closedSquare, "螺旋", "圆弧", helixLen + 40.0 + 10.0),
                ("封闭 Ramp", closedSquare, "沿形状斜进刀", "圆弧", rampLen + 40.0 + 10.0),
                ("封闭 Plunge", closedSquare, "插削", "圆弧", 10.0 + 40.0 + 10.0),
                ("开放 Arc", openPolyline, "螺旋", "圆弧", 10.0 + arcLen + 30.0 + 10.0),
                ("开放 Linear", openPolyline, "螺旋", "线性", 10.0 + 5.0 + 30.0 + 10.0),
            };

            bool casesOk = true;
            foreach (var c in cases)
            {
                SetInt(reopened, "TRT_TRAJ_COUNT", 1);
                SetString(reopened, "TRT_TRAJ_0", c.traj);
                SetString(reopened, "TRT_CLOSED_ENTRY", c.closedEntry);
                SetString(reopened, "TRT_OPEN_ENTRY", c.openEntry);
                SetString(reopened, "TRT_Z_MODE", "ABS");
                SetString(reopened, "TRT_Z_VALUES", "0");
                SetInt(reopened, "TRT_PLAN_VERSION", 2);
                SetString(reopened, "TRT_PATTERN", "轮廓");
                SetString(reopened, "TRT_STEPOVER_TYPE", "恒定");
                SetReal(reopened, "TRT_SAFE_CLEARANCE", 10.0);
                SetReal(reopened, "TRT_HELIX_RADIUS", 5.0);
                SetReal(reopened, "TRT_HELIX_PITCH", 5.0);
                SetReal(reopened, "TRT_RAMP_ANGLE", 30.0);
                SetReal(reopened, "TRT_ARC_RADIUS", 5.0);
                SetReal(reopened, "TRT_LEAD_IN_LENGTH", 5.0);
                SetReal(reopened, "TRT_CUT_FEED", 0.0);
                SetReal(reopened, "TRT_PLUNGE_FEED", 0.0);
                SetReal(reopened, "TRT_LEAD_FEED", 0.0);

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

            bool allPass = createPass && reopenOk && v1Ok && backV2Ok && casesOk;
            log("=== 收尾保存与关闭 ===");
            if (allPass)
            {
                try
                {
                    // 收尾前恢复主测试（两条 110 边、开放 Arc）状态再保存，便于重开检查
                    SetInt(reopened, "TRT_TRAJ_COUNT", 2);
                    SetString(reopened, "TRT_TRAJ_0", "105,105;105,-5");
                    SetString(reopened, "TRT_TRAJ_1", "-5,105;-5,-5");
                    SetString(reopened, "TRT_CLOSED_ENTRY", "螺旋");
                    SetString(reopened, "TRT_OPEN_ENTRY", "圆弧");
                    SetInt(reopened, "TRT_PLAN_VERSION", 2);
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

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6;
    private static string Mark(bool ok) => ok ? "OK" : "FAIL";
    private static string Mk2(bool ok, double expected) => ok ? "OK" : ("FAIL（预期 " + F(expected) + "）");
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
