using System;
using System.Diagnostics;
using NXOpen;
using CamOperation = NXOpen.CAM.Operation;
using NXOpen.CAM;

namespace TrtBlockUiPrototype
{
    /// <summary>
    /// NX 插件入口（文件 → 执行 → NX Open / Ctrl+U 选择本 DLL）。
    /// 弹出 Block Styler 对话框；确定后只写入工序属性，然后正常返回。
    /// 不在这里调用 CAMSetup.GenerateToolPath：从「文件 → 执行 → NX Open」的 user exit
    /// 同步生成时，NX 会在生成完成后中止这个临时线程并抛 ThreadAbortException（刀路其实已生成）。
    /// 改为由用户在 NX 工序里点「生成」；若启动时 TRT_UDOP 指向本 DLL，NX 会调用本 DLL
    /// 里的实验 UDOP（读工序属性点列）。
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            try
            {
                TrajEditorDialog.Log("===== Plugin entry (File > Execute > NX Open) =====");
                TrajEditorDialog.Log("pid=" + Process.GetCurrentProcess().Id
                    + " TRT_UDOP=" + (Environment.GetEnvironmentVariable("TRT_UDOP") ?? "(null)")
                    + " TRT_PROTO_OP=" + (Environment.GetEnvironmentVariable("TRT_PROTO_OP") ?? "(null)"));
                string targetName;
                bool ok = TrajEditorDialog.Show(null, out targetName);
                TrajEditorDialog.Log("Plugin dialog returned ok=" + ok + " target=" + targetName);
                if (!ok) return 0;

                CamOperation op = TrajEditorDialog.LastTargetOperation;
                if (op == null)
                {
                    TrajEditorDialog.Log("ERROR: no target op after dialog");
                    return 1;
                }

                double len = -1;
                try { len = op.GetToolpathLength(); } catch { }
                string status = "";
                try { status = op.GetStatus().ToString(); } catch { }
                TrajEditorDialog.Log("Plugin done: attributes written for op=" + op.Name
                    + "; NOT auto-regenerating from NX Open user exit. Click Generate in NX to run the UDOP."
                    + " (toolpath before manual Generate: len=" + len.ToString("0.####") + " status=" + status + ")");
                return 0;
            }
            catch (Exception ex)
            {
                TrajEditorDialog.Log("Plugin entry ERR: " + ex);
                try
                {
                    UI.GetUI().NXMessageBox.Show("轨迹编辑器原型", NXMessageBox.DialogType.Error, ex.ToString());
                }
                catch { }
                return 1;
            }
        }

        public static int GetUnloadOption(string arg)
        {
            return Convert.ToInt32(Session.LibraryUnloadOption.Immediately);
        }
    }
}
