using System;
using System.Collections.Generic;
using System.Globalization;
using NXOpen;
using NXOpen.CAM;
using NXOpen.UF;

namespace TrtUdopTest
{
    /// <summary>
    /// TRT UDOP 试验 v2：**参数存在工序属性里，Generate 时读出来用**。
    ///
    /// 工序属性（在工序上，用 NXObject.SetAttribute 写）：
    ///   TRT_LEN    (Real)    每条线的长度 mm，默认 20
    ///   TRT_STEP   (Real)    两条线之间的间距 mm，默认 10
    ///   TRT_PASSES (Integer) 画几条线，默认 1
    ///
    /// Generate 时：先从工序读这三个属性 → 用 UF Path API 按参数画线。
    /// 证明「参数存工序 + 重新生成能带出来」。
    ///
    /// UserParams：仍弹消息框（以后换成 TRT 的参数界面）。
    /// </summary>
    public class UdopEntry
    {
        private const double DefLen = 20.0;
        private const double DefStep = 10.0;
        private const int DefPasses = 1;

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
                    info = TryReadParams(operName, ref len, ref step, ref passes,
                        ref zMode, ref zValues, ref z0, ref zStep, ref zCount);
                }
                catch (Exception ex)
                {
                    info = "(读参数失败: " + ex.Message + ")";
                }

                // ---------- ② 算切削层 Z：绝对列表 或 增量 ----------
                List<double> layers = BuildLayers(zMode, zValues, z0, zStep, zCount);

                // ---------- ③ 用 UF Path API 在每一层 Z 上画线 ----------
                ufs.Path.InitToolPath(pathPtr);

                foreach (double z in layers)
                {
                    for (int i = 0; i < passes; i++)
                    {
                        double y = i * step;
                        AddLine(ufs, pathPtr, 0, y, z, len, y, z);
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

                string msg = "已生成 " + layers.Count + " 层 × " + passes + " 条线：长 " + len + "、间距 " + step
                    + "；Z=[" + zList + "]（工序: " + operName + "）\n" + info;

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
                    System.IO.File.AppendAllText(System.IO.Path.Combine(dllDir, "TRT_UdopTest.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg.Replace("\n", " | ") + Environment.NewLine);
                }
                catch { }
            }

            return 0;
        }

        /// <summary>从工序属性读 TRT_LEN / TRT_STEP / TRT_PASSES</summary>
        private static string TryReadParams(string operName, ref double len, ref double step, ref int passes,
            ref string zMode, ref string zValues, ref double z0, ref double zStep, ref int zCount)
        {
            Session sess = Session.GetSession();
            Part work = sess.Parts.Work;
            if (work == null) return "(没有工作部件)";

            CAMSetup setup = work.CAMSetup;
            if (setup == null) return "(没有 CAMSetup)";

            NXObject obj = null;

            // 先试 NX 给的「当前退出对象」
            try
            {
                object exitObj = setup.GetCamExitObject();
                obj = exitObj as NXObject;
            }
            catch { }

            // 兜底：按工序名从集合里找
            if (obj == null)
            {
                foreach (TaggedObject t in setup.CAMOperationCollection.ToArray())
                {
                    if (t is NXOpen.CAM.Operation op && op.Name == operName)
                    {
                        obj = op;
                        break;
                    }
                }
            }

            if (obj == null) return "(找不到工序对象)";

            string got = "";
            try { len = obj.GetRealAttribute("TRT_LEN"); got += " LEN=" + len; } catch { }
            try { step = obj.GetRealAttribute("TRT_STEP"); got += " STEP=" + step; } catch { }
            try { passes = obj.GetIntegerAttribute("TRT_PASSES"); got += " PASSES=" + passes; } catch { }
            try { zMode = obj.GetStringAttribute("TRT_Z_MODE"); got += " Z_MODE=" + zMode; } catch { }
            try { zValues = obj.GetStringAttribute("TRT_Z_VALUES"); got += " Z_VALUES=" + zValues; } catch { }
            try { z0 = obj.GetRealAttribute("TRT_Z0"); got += " Z0=" + z0; } catch { }
            try { zStep = obj.GetRealAttribute("TRT_ZSTEP"); got += " ZSTEP=" + zStep; } catch { }
            try { zCount = obj.GetIntegerAttribute("TRT_ZCOUNT"); got += " ZCOUNT=" + zCount; } catch { }

            return "读到的属性:" + (got.Length > 0 ? got : " (没有，用默认)");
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

        /// <summary>两点直线运动（切削）</summary>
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
