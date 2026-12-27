using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using NXOpen;
using NXOpen.CAM;
using NXOpen.UF;
using TrtBlockUiPrototype;

namespace TrtUdopTest
{
    /// <summary>
    /// 实验用 UDOP 入口（只用于 Block UI 原型测试，不改生产 UdopTest）：
    ///   · UserParams：显示 Block UI Styler 对话框（TrajEditorDialog），可在 NX 里选边、写工序属性；
    ///   · Generate：读取工序属性 TRT_TRAJ_COUNT / TRT_TRAJ_i（点列快照）→ 按切削层 Z 生成轨迹；
    ///     没有属性时退回 TRT_LEN/STEP/PASSES 试验线。
    /// 由 NX 启动时的环境变量 TRT_UDOP 指向本 DLL 后生效（见 run_nx_prototype.bat）。
    /// </summary>
    public class UdopEntry
    {
        private const double DefLen = 20.0;
        private const double DefStep = 10.0;
        private const int DefPasses = 1;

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
            TrajEditorDialog.Log("UDOP entry: pid=" + Process.GetCurrentProcess().Id
                + " purpose=" + purpose + " TRT_UDOP=" + (Environment.GetEnvironmentVariable("TRT_UDOP") ?? "(null)")
                + " op=" + operName);

            if (purpose == UFUdop.Purpose.UserParams)
            {
                TrajEditorDialog.Log("UDOP UserParams entered: op=" + operName);
                try
                {
                    string target;
                    bool ok = TrajEditorDialog.Show(operName, out target);
                    TrajEditorDialog.Log("UDOP UserParams dialog returned ok=" + ok + " target=" + target);
                }
                catch (Exception ex)
                {
                    TrajEditorDialog.Log("UDOP UserParams dialog ERR: " + ex);
                    try
                    {
                        ui.NXMessageBox.Show("轨迹编辑器原型", NXMessageBox.DialogType.Error,
                            "Block UI 对话框未能从 UDOP UserParams 显示：\n" + ex.Message);
                    }
                    catch { }
                }
                return 0;
            }

            if (purpose == UFUdop.Purpose.Generate)
            {
                double len = DefLen;
                double step = DefStep;
                int passes = DefPasses;
                string zMode = "ABS";
                string zValues = "0";
                double z0 = 0, zStep = 1;
                int zCount = 1;
                string info = "";
                string edgeInfo = "";

                NXOpen.CAM.Operation op = null;
                try
                {
                    op = FindOperation(operName);
                    info = TryReadParams(op, ref len, ref step, ref passes,
                        ref zMode, ref zValues, ref z0, ref zStep, ref zCount);
                }
                catch (Exception ex) { info = "(读参数失败: " + ex.Message + ")"; }

                List<double> layers = BuildLayers(zMode, zValues, z0, zStep, zCount);

                List<List<double[]>> edgePaths = new List<List<double[]>>();
                try { edgePaths = TryReadTrajectoryAttributes(op, out edgeInfo); }
                catch (Exception ex) { edgeInfo = "(读轨迹属性失败: " + ex.Message + ")"; }

                ufs.Path.InitToolPath(pathPtr);
                if (edgePaths.Count > 0)
                {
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

                TrajEditorDialog.Log("UDOP Generate: " + msg.Replace("\n", " | "));
                try
                {
                    Session sess = Session.GetSession();
                    sess.ListingWindow.Open();
                    sess.ListingWindow.WriteLine("[TRT BlockUI 原型 UDOP] " + msg.Replace("\n", " | "));
                }
                catch { }
            }

            return 0;
        }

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
                    if (op != null && op.Name == operName) { obj = op; break; }
                }
            }
            return obj as NXOpen.CAM.Operation;
        }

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

        private static List<List<double[]>> TryReadTrajectoryAttributes(NXOpen.CAM.Operation op, out string info)
        {
            List<List<double[]>> paths = new List<List<double[]>>();
            info = "";
            if (op == null) { info = "(轨迹边: 找不到工序对象)"; return paths; }

            int count = 0;
            try { count = op.GetIntegerAttribute("TRT_TRAJ_COUNT"); } catch { }
            if (count <= 0) { info = "(未选轨迹边：无 TRT_TRAJ_COUNT 属性)"; return paths; }
            if (count > 2000) count = 2000;

            int totalPts = 0, bad = 0;
            for (int i = 0; i < count; i++)
            {
                string raw = null;
                try { raw = op.GetStringAttribute("TRT_TRAJ_" + i.ToString(CultureInfo.InvariantCulture)); } catch { }
                if (string.IsNullOrWhiteSpace(raw)) { bad++; continue; }

                List<double[]> path = new List<double[]>();
                string[] parts = raw.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string part in parts)
                {
                    string[] xy = part.Split(',');
                    double x, y;
                    if (xy.Length >= 2
                        && double.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                        && double.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                    {
                        path.Add(new double[] { x, y, 0 });
                    }
                }
                if (path.Count >= 2) { paths.Add(path); totalPts += path.Count; }
                else bad++;
            }

            info = "(轨迹边: 工序属性 TRT_TRAJ_COUNT=" + count + "，段 " + paths.Count + "，点 " + totalPts
                + (bad > 0 ? "，跳过 " + bad : "") + ")";
            return paths;
        }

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
                string[] parts = raw.Split(new char[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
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
