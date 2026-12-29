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
/// 生产 v1 端到端验收（仅测试命令 --test-v1，对副本运行）：
///   选两条 110 边 → OpCreate（属性快照、父组 WORKPIECE、无新 MILL_BND）
///   → 新建工序默认写 TRT_PLAN_VERSION=2（v1.5）
///   → 本命令把属性显式切回 1 验证 v1 兼容：375.563491861 → 保存 → 关闭 → 重开 → 再生成。
///
/// 注意：保存/关闭/重开会调用 CloseAll，只能在专用测试 NX 会话里跑，不能对正在编辑的 NX 用。
/// </summary>
internal static class V1Test
{
    private const double ExpectedLength = 375.563491861;
    private const double LengthTol = 0.001;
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
                log("用法: TRT.exe --test-v1 <副本.prt>");
                return;
            }
            partPath = partPath!.Trim('"');
            string fileName = IOPath.GetFileName(partPath);
            if (string.Equals(fileName, "Test1_ui.prt", StringComparison.OrdinalIgnoreCase))
            {
                log("[失败] 请使用测试件副本（不要直接对 Test1_ui.prt 跑 --test-v1；本命令会保存/关闭部件）。");
                return;
            }
            reportPath = IOPath.Combine(IOPath.GetDirectoryName(partPath) ?? ".", "v1test_result.txt");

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

            // ---- 找两条 110 测试边（按端点方向匹配，忽略 Z；快照只取 MCS XY） ----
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
            log("  选中: #" + e1.Tag + " 长 " + F(e1.GetLength()) + " (105,105→105,-5)，#"
                + e2.Tag + " 长 " + F(e2.GetLength()) + " (-5,105→-5,-5)；沿用 WORKPIECE 已有部件几何，不传 bodyTag。");

            var st = new ToolpathSettings
            {
                OperationName = "TRT_V1_TEST",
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
                SpindleRpm = 3000m
            };

            log("=== OpCreate.OnPart（选边→属性快照→工序→生成） ===");
            bool ok = OpCreate.OnPart(s, w, "TRT", "FULL-FEATURED_MACHINING", "TRT_V1_TEST", "D12",
                st, default, log, trajectoryTags: new[] { e1.Tag, e2.Tag });
            if (!ok)
            {
                log("[失败] OpCreate 返回 false: " + OpCreate.LastFailure);
                return;
            }

            // ---- 找新建工序 & 校验 ----
            CamOperation? newOp = null;
            foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
            {
                if (o is CamOperation op && !beforeOps.Contains(op.Name) && op.Name.StartsWith("TRT_V1_TEST", StringComparison.OrdinalIgnoreCase))
                {
                    newOp = op;
                    break;
                }
            }
            if (newOp == null) { log("[失败] 找不到新建工序"); return; }
            string newOpName = newOp.Name;
            int planVersionAfterCreate = GetInt(newOp, "TRT_PLAN_VERSION");
            double lenAfterCreateV2 = newOp.GetToolpathLength();

            // 新建工序默认 v1.5（PLAN_VERSION=2）；本命令后续验证 v1 兼容：显式切回 1 再生成。
            bool planVersionOk = planVersionAfterCreate == 2;
            if (planVersionOk)
            {
                SetInt(newOp, "TRT_PLAN_VERSION", 1);
                setup.GenerateToolPath(new CAMObject[] { newOp });
            }

            string parentGeom = "";
            try { parentGeom = newOp.ParentGeometry?.Name ?? ""; } catch { }
            double lenAfterCreate = newOp.GetToolpathLength();
            int trajCount = GetInt(newOp, "TRT_TRAJ_COUNT");
            string traj0 = GetString(newOp, "TRT_TRAJ_0");
            string traj1 = GetString(newOp, "TRT_TRAJ_1");
            string info = GetString(newOp, "TRT_TRAJ_INFO");
            string pattern = GetString(newOp, "TRT_PATTERN");
            string zMode = GetString(newOp, "TRT_Z_MODE");
            string zValues = GetString(newOp, "TRT_Z_VALUES");

            var afterGeom = new List<string>();
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
                if (o is FeatureGeometry fg) afterGeom.Add(fg.Name);
            var newGeom = afterGeom.Where(n => !beforeGeom.Contains(n)).ToList();

            log("=== 校验创建结果 ===");
            log("  工序=" + newOp.Name + "，类型=" + newOp.GetType().Name + "，父几何组=" + parentGeom);
            log("  TRT_PLAN_VERSION(新建默认)=" + planVersionAfterCreate + "，默认 v1.5 长度=" + F(lenAfterCreateV2));
            log("  切回 TRT_PLAN_VERSION=1 后刀轨长度=" + F(lenAfterCreate));
            log("  TRT_TRAJ_COUNT=" + trajCount + "，TRT_TRAJ_0=" + traj0 + "，TRT_TRAJ_1=" + traj1);
            log("  TRT_TRAJ_INFO=" + info);
            log("  TRT_PATTERN=" + pattern + "，TRT_Z_MODE=" + zMode + "，TRT_Z_VALUES=" + zValues);
            log("  几何组: 前=" + beforeGeom.Count + " 后=" + afterGeom.Count + " 新增=[" + string.Join(", ", newGeom) + "]");

            bool parentOk = parentGeom.IndexOf("WORKPIECE", StringComparison.OrdinalIgnoreCase) >= 0;
            bool geomOk = newGeom.Count == 0;
            bool countOk = trajCount == 2 && traj0.Length > 0 && traj1.Length > 0;
            bool infoOk = info.IndexOf("TRT OpCreate v1", StringComparison.OrdinalIgnoreCase) >= 0
                && info.IndexOf("coords=MCS", StringComparison.OrdinalIgnoreCase) >= 0;
            bool lenOk = planVersionOk && Math.Abs(lenAfterCreate - ExpectedLength) <= LengthTol;
            bool patternOk = pattern == "轮廓";
            bool createPass = parentOk && geomOk && countOk && infoOk && lenOk && patternOk;
            log("  检查: 父组=WORKPIECE " + Mark(parentOk) + "；无新几何组(不再建 MILL_BND) " + Mark(geomOk)
                + "；快照 2 段 " + Mark(countOk) + "；INFO " + Mark(infoOk)
                + "；PLAN_VERSION=2 " + Mark(planVersionOk) + "；v1 兼容长度 375.5635 " + Mark(lenOk)
                + "；Pattern=轮廓 " + Mark(patternOk));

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

            double lengthReopen = reopened.GetToolpathLength();
            setup.GenerateToolPath(new CAMObject[] { reopened });
            double lengthRegen = reopened.GetToolpathLength();
            int reopenCount = GetInt(reopened, "TRT_TRAJ_COUNT");
            string reopenInfo = GetString(reopened, "TRT_TRAJ_INFO");
            bool reopenOk = Math.Abs(lengthReopen - ExpectedLength) <= LengthTol
                && Math.Abs(lengthRegen - ExpectedLength) <= LengthTol
                && reopenCount == 2
                && reopenInfo.IndexOf("TRT OpCreate v1", StringComparison.OrdinalIgnoreCase) >= 0;
            log("  重开后: 属性 TRT_TRAJ_COUNT=" + reopenCount + "，INFO=" + reopenInfo);
            log("  重开后刀轨长度=" + F(lengthReopen) + "；再次 Generate 后=" + F(lengthRegen) + " " + Mark(reopenOk));

            bool allPass = createPass && reopenOk;
            log("=== 收尾保存与关闭 ===");
            if (allPass)
            {
                try
                {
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
            // 仍尽量写报告
        }
        finally
        {
            if (!string.IsNullOrEmpty(reportPath))
            {
                try { File.WriteAllText(reportPath!, string.Join(Environment.NewLine, report), new UTF8Encoding(false)); } catch { }
            }
        }
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= CoordTol;
    private static string Mark(bool ok) => ok ? "OK" : "FAIL";
    private static string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

#pragma warning disable CS0618
    private static string GetString(CamOperation op, string name)
    {
        try { return op.GetStringAttribute(name) ?? ""; } catch { return ""; }
    }

    private static int GetInt(CamOperation op, string name)
    {
        try { return op.GetIntegerAttribute(name); } catch { return -1; }
    }

    private static void SetInt(CamOperation op, string name, int value)
    {
        try { op.SetAttribute(name, value); } catch { }
    }
#pragma warning restore CS0618
}
