using System;
using NXOpen;
using NXOpen.UF;

namespace TrtUdopTest
{
    /// <summary>
    /// TRT UDOP 最小试验（不碰 TRT 正式代码）。
    ///
    /// 结构与 NX 官方示例 UGOPEN\SampleNXOpenApplications\DotNet\CAM\create_UDOP.cs 一样，
    /// 只是把刀路简化成 3 个点的折线：
    ///
    ///   UserParams（用户参数） → 弹一个 NX 消息框，证明 NX 会调到这里
    ///   Generate  （生成）     → 用 UF Path API 画一条 3 点刀路
    ///
    /// 参数怎么存（以后再做）：
    ///   attribute（uf_attr）或 用户定义对象（uf_udobj）
    /// </summary>
    public class UdopEntry
    {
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
                ufs.Path.InitToolPath(pathPtr);

                UFPath.LinearMotion m = new UFPath.LinearMotion();
                m.feed_value = 0;
                m.type = UFPath.MotionType.MotionTypeCut;
                m.feed_unit = UFPath.FeedUnit.FeedUnitNone;

                double[] tAxis = { 0, 0, 1 };
                double[] pos = { 0, 0, 0 };

                m.tool_axis = tAxis;
                m.position = pos;
                ufs.Path.CreateLinearMotion(pathPtr, ref m);

                m.position = new double[] { 20, 0, 0 };
                ufs.Path.CreateLinearMotion(pathPtr, ref m);

                m.position = new double[] { 20, 20, 0 };
                ufs.Path.CreateLinearMotion(pathPtr, ref m);

                ufs.Path.EndToolPath(pathPtr);

                ui.NXMessageBox.Show("TRT UDOP",
                    NXMessageBox.DialogType.Information,
                    "已生成 3 点刀路（工序: " + operName + "）");
            }

            return 0;
        }

        public static int GetUnloadOption(string arg)
        {
            return (int)NXOpen.Session.LibraryUnloadOption.Immediately;
        }
    }
}
