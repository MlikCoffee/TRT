using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NXOpen;
using NXOpen.CAM;
using NXOpen.UF;

namespace TrtUdopTest
{
    /// <summary>
    /// TRT UDOP：
    ///   ① 工序父几何组是 MILL_BND（选了边/曲线）→ 从 PartBoundary 的边界成员读边，
    ///      用 UF_MODL_ask_curve_points 离散成点列，再按切削层的每层 Z 铺轨迹；
    ///   ② 否则沿用试验线：TRT_LEN / TRT_STEP / TRT_PASSES。
    ///
    /// 工序属性（OpCreate 写入）：
    ///   TRT_PROCESS / TRT_Z_MODE / TRT_Z_VALUES / TRT_Z0 / TRT_ZSTEP / TRT_ZCOUNT
    ///   TRT_LEN / TRT_STEP / TRT_PASSES（未选边时的试验线参数）
    ///
    /// 坐标说明：第一版直接使用绝对坐标（MCS 恒等时等价）；MCS 非恒等时
    /// 的 XY/Z 换算后续再做。
    /// </summary>
    public class UdopEntry
    {
        private const double DefLen = 20.0;
        private const double DefStep = 10.0;
        private const int DefPasses = 1;

        // 边离散：弦高 0.05mm、角度 0.1rad、不限制最大步长（0 = 按曲率自适应）
        private const double ChordTol = 0.05;
        private const double AngleTol = 0.1;
        private const double StepTol = 0.0;

        /// <summary>NX 调用的入口（purpose = UserParams / Generate）</summary>
        public static int udop(string inString)
        {
            UFSession ufs = UFSession.GetUFSession();
            UI ui = UI.GetUI();

            IntPtr udopPtr = IntPtr.Zero;
            IntPtr operPtr = IntPtr.Zero;
            IntPtr pathPtr = IntPtr.Zero;
            UFUdop.Purpose purpose;

            ufs.Udop.AskUdop(IntPtr.Zero, out udopPtr);
            ufs.Udop.AskOper(udopPtr, out operPtr);
            ufs.Udop.AskPurpose(udopPtr, out purpose);

            string operName = "";
            ufs.Oper.AskName(operPtr, out operName);
            ufs.Oper.AskPath(operPtr, out pathPtr);

            if (purpose == UFUdop.Purpose.UserParams)
            {
                ui.NXMessageBox.Show("TRT UDOP",
                    NXMessageBox.DialogType.Information,
                    "UserParams 被调用（工序: " + operName + "）\n以后这里换成 TRT 的参数界面。");
                return 0;
            }

            if (purpose == UFUdop.Purpose.Generate)
            {
                // ---------- ① 从工序属性读参数 ----------
                double len = DefLen;
                double step = DefStep;
                int passes = DefPasses;
                string zMode = "ABS";
                string zValues = "0";
                double z0 = 0, zStep = 1;
                int zCount = 1;
                string info = "";

                try
                {
                    NXOpen.CAM.Operation op = FindOperation(operName);
                    info = TryReadParams(op, ref len, ref step, ref passes,
                        ref zMode, ref zValues, ref z0, ref zStep, ref zCount);
                }
                catch (Exception ex)
                {
                    info = "(读参数失败: " + ex.Message + ")";
                }

                // ---------- ② 算切削层 Z：绝对列表 或 增量 ----------
                List<double> layers = BuildLayers(zMode, zValues, z0, zStep, zCount);

                // ---------- ③ 轨迹边（MILL_BND）或试验线 ----------
                List<List<double[]>> edgePaths = new List<List<double[]>>();
                string edgeInfo = "";
                try
                {
                    edgePaths = TryReadBoundaryPaths(operName, ufs, out edgeInfo);
                }
                catch (Exception ex)
                {
                    edgeInfo = "(读轨迹边失败: " + ex.Message + ")";
                }

                // ---------- ④ 用 UF Path API 在每一层 Z 上画 ----------
                ufs.Path.InitToolPath(pathPtr);

                if (edgePaths.Count > 0)
                {
                    /**** 选边模式：每层 Z 上按边界成员顺序铺 XY 轨迹 ****/
                    foreach (double z in layers)
                    {
                        foreach (List<double[]> path in edgePaths)
                        {
                            if (path.Count >= 2) AddPolyline(ufs, pathPtr, path, z);
                        }
                    }
                }
                else
                {
                    /**** 未选边：沿用默认试验线 ****/
                    foreach (double z in layers)
                    {
                        for (int i = 0; i < passes; i++)
                        {
                            double y = i * step;
                            AddLine(ufs, pathPtr, 0, y, z, len, y, z);
                        }
                    }
                }

                ufs.Path.EndToolPath(pathPtr);

                string zList = "";
                for (int i = 0; i < layers.Count && i < 10; i++)
                {
                    if (i > 0) zList += ", ";
                    zList += layers[i].ToString("0.###", CultureInfo.InvariantCulture);
                }
                if (layers.Count > 10) zList += ", ...";

                string msg;
                if (edgePaths.Count > 0)
                {
                    int totalPts = 0;
                    foreach (List<double[]> p in edgePaths) totalPts += p.Count;
                    msg = "已生成 " + layers.Count + " 层 × " + edgePaths.Count + " 条轨迹边（" + totalPts + " 点）：Z=[" + zList
                        + "]（工序: " + operName + "）\n" + info + " " + edgeInfo;
                }
                else
                {
                    msg = "已生成 " + layers.Count + " 层 × " + passes + " 条线：长 " + len + "、间距 " + step
                        + "；Z=[" + zList + "]（工序: " + operName + "）\n" + info
                        + (edgeInfo.Length > 0 ? " " + edgeInfo : "");
                }

                // 生成时不再弹模态框（会卡住自动化/连续生成）；写 NX 信息窗口 + DLL 旁日志
                try
                {
                    Session sess = Session.GetSession();
                    sess.ListingWindow.Open();
                    sess.ListingWindow.WriteLine("[TRT UDOP] " + msg.Replace("\n", " | "));
                }
                catch { }
                try
                {
                    string dllDir = System.IO.Path.GetDirectoryName(typeof(UdopEntry).Assembly.Location);
                    File.AppendAllText(System.IO.Path.Combine(dllDir, "TRT_UdopTest.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg.Replace("\n", " | ") + Environment.NewLine);
                }
                catch { }
            }

            return 0;
        }

        /// <summary>找当前工序对象：先试 NX 给的退出对象，兜底按工序名从集合里找</summary>
        private static NXOpen.CAM.Operation FindOperation(string operName)
        {
            Session sess = Session.GetSession();
            Part work = sess.Parts.Work;
            if (work == null) return null;

            CAMSetup setup = work.CAMSetup;
            if (setup == null) return null;

            NXObject obj = null;
            try
            {
                object exitObj = setup.GetCamExitObject();
                obj = exitObj as NXObject;
            }
            catch { }

            if (obj == null)
            {
                foreach (TaggedObject t in setup.CAMOperationCollection.ToArray())
                {
                    NXOpen.CAM.Operation op = t as NXOpen.CAM.Operation;
                    if (op != null && op.Name == operName)
                    {
                        obj = op;
                        break;
                    }
                }
            }

            return obj as NXOpen.CAM.Operation;
        }

        /// <summary>从工序属性读 TRT_LEN / TRT_STEP / TRT_PASSES / 切削层</summary>
        private static string TryReadParams(NXOpen.CAM.Operation op, ref double len, ref double step, ref int passes,
            ref string zMode, ref string zValues, ref double z0, ref double zStep, ref int zCount)
        {
            if (op == null) return "(找不到工序对象)";

            string got = "";
            try { len = op.GetRealAttribute("TRT_LEN"); got += " LEN=" + len; } catch { }
            try { step = op.GetRealAttribute("TRT_STEP"); got += " STEP=" + step; } catch { }
            try { passes = op.GetIntegerAttribute("TRT_PASSES"); got += " PASSES=" + passes; } catch { }
            try { zMode = op.GetStringAttribute("TRT_Z_MODE"); got += " Z_MODE=" + zMode; } catch { }
            try { zValues = op.GetStringAttribute("TRT_Z_VALUES"); got += " Z_VALUES=" + zValues; } catch { }
            try { z0 = op.GetRealAttribute("TRT_Z0"); got += " Z0=" + z0; } catch { }
            try { zStep = op.GetRealAttribute("TRT_ZSTEP"); got += " ZSTEP=" + zStep; } catch { }
            try { zCount = op.GetIntegerAttribute("TRT_ZCOUNT"); got += " ZCOUNT=" + zCount; } catch { }

            return "读到的属性:" + (got.Length > 0 ? got : " (没有，用默认)");
        }

        /// <summary>
        /// 从工序父几何组（FeatureGeometry / MILL_BND）的 PartBoundary 读边界成员（Edge/Curve），
        /// 离散成点列。返回多段；没有选边（父组不是 MILL_BND 或边界为空）时返回空列表。
        /// </summary>
        private static List<List<double[]>> TryReadBoundaryPaths(string operName, UFSession ufs, out string info)
        {
            List<List<double[]>> paths = new List<List<double[]>>();
            info = "";

            NXOpen.CAM.Operation op = FindOperation(operName);
            if (op == null) { info = "(轨迹边: 找不到工序对象)"; return paths; }

            Session sess = Session.GetSession();
            Part work = sess.Parts.Work;
            if (work == null) { info = "(轨迹边: 没有工作部件)"; return paths; }
            CAMSetup setup = work.CAMSetup;
            if (setup == null) { info = "(轨迹边: 没有 CAMSetup)"; return paths; }

            NCGroup parent = null;
            try { parent = op.ParentGeometry; } catch { }
            FeatureGeometry fg = parent as FeatureGeometry;
            if (fg == null)
            {
                info = "(未选轨迹边：工序父几何组 " + (parent == null ? "null" : parent.Name) + ")";
                return paths;
            }

            MillBoundaryGeomBuilder builder = null;
            try
            {
                builder = setup.CAMGroupCollection.CreateMillBoundaryGeomBuilder(fg);
                Boundary pb = builder.PartBoundary;
                BoundarySetList sets = pb.BoundaryList;
                int seg = 0, ptsTotal = 0, skipped = 0;

                for (int i = 0; i < sets.Length; i++)
                {
                    BoundarySet bs = sets.FindItem(i);
                    BoundaryMemberSetList members = bs.BoundaryMemberList;
                    for (int j = 0; j < members.Length; j++)
                    {
                        TaggedObject geo = members.FindItem(j).Geometry;
                        if (geo == null || (!(geo is Edge) && !(geo is Curve))) { skipped++; continue; }

                        int num = 0;
                        double[] pts = null;
                        try
                        {
                            // 实测：AskCurvePoints 直接接受 Edge tag；stol=0 时按弦高/角度自适应
                            ufs.Modl.AskCurvePoints(geo.Tag, ChordTol, AngleTol, StepTol, out num, out pts);
                        }
                        catch (Exception ex)
                        {
                            skipped++;
                            info += " [边 " + (seg + 1) + " 离散失败: " + ex.Message + "]";
                            continue;
                        }
                        if (pts == null || num < 2) { skipped++; continue; }

                        List<double[]> path = new List<double[]>(num);
                        for (int k = 0; k < num; k++)
                            path.Add(new double[] { pts[k * 3], pts[k * 3 + 1], pts[k * 3 + 2] });
                        paths.Add(path);
                        seg++;
                        ptsTotal += num;
                    }
                }

                info = "(轨迹边: MILL_BND=" + fg.Name + "，边界集 " + sets.Length + "，段 " + seg
                    + "，点 " + ptsTotal + (skipped > 0 ? "，跳过 " + skipped : "") + ")";
            }
            catch (Exception ex)
            {
                info = "(读 MILL_BND 轨迹边失败: " + ex.Message + ")";
            }
            finally
            {
                if (builder != null) { try { builder.Destroy(); } catch { } }
            }

            return paths;
        }

        /// <summary>
        /// ABS：按 TRT_Z_VALUES 的 Z 列表（逗号/分号/空格分隔）；
        /// INC：从 TRT_Z0 开始，每层 TRT_ZSTEP，共 TRT_ZCOUNT 层。
        /// 没值就退化成 Z=0（保持旧行为）。
        /// </summary>
        private static List<double> BuildLayers(string mode, string values, double z0, double zStep, int count)
        {
            var layers = new List<double>();

            if (string.Equals(mode, "INC", StringComparison.OrdinalIgnoreCase))
            {
                if (count < 1) count = 1;
                if (count > 1000) count = 1000;
                for (int i = 0; i < count; i++) layers.Add(z0 + i * zStep);
            }
            else
            {
                string raw = values ?? "";
                string[] parts = raw.Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string part in parts)
                {
                    double v;
                    if (double.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        layers.Add(v);
                }
            }

            if (layers.Count == 0) layers.Add(0.0);
            return layers;
        }

        /// <summary>选边轨迹：一条边的离散点列按层 Z 连成切削折线（XY 用边上的点，Z 用切削层）</summary>
        private static void AddPolyline(UFSession ufs, IntPtr pathPtr, List<double[]> pts, double z)
        {
            UFPath.LinearMotion m = new UFPath.LinearMotion();
            m.feed_value = 0;
            m.type = UFPath.MotionType.MotionTypeCut;
            m.feed_unit = UFPath.FeedUnit.FeedUnitNone;
            m.tool_axis = new double[] { 0, 0, 1 };

            for (int i = 0; i < pts.Count; i++)
            {
                m.position = new double[] { pts[i][0], pts[i][1], z };
                ufs.Path.CreateLinearMotion(pathPtr, ref m);
            }
        }

        /// <summary>两点直线运动（切削，试验线用）</summary>
        private static void AddLine(UFSession ufs, IntPtr pathPtr,
            double x1, double y1, double z1, double x2, double y2, double z2)
        {
            UFPath.LinearMotion m = new UFPath.LinearMotion();
            m.feed_value = 0;
            m.type = UFPath.MotionType.MotionTypeCut;
            m.feed_unit = UFPath.FeedUnit.FeedUnitNone;
            m.tool_axis = new double[] { 0, 0, 1 };

            m.position = new double[] { x1, y1, z1 };
            ufs.Path.CreateLinearMotion(pathPtr, ref m);

            m.position = new double[] { x2, y2, z2 };
            ufs.Path.CreateLinearMotion(pathPtr, ref m);
        }

        public static int GetUnloadOption(string arg)
        {
            return (int)NXOpen.Session.LibraryUnloadOption.Immediately;
        }
    }
}
