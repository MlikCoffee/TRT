using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using IOPath = System.IO.Path;
using System.Text;
using NXOpen;
using CamOperation = NXOpen.CAM.Operation;
using NXOpen.BlockStyler;
using NXOpen.CAM;
using NXOpen.UF;

namespace TrtBlockUiPrototype
{
    /// <summary>
    /// 实验原型：Block UI Styler 对话框（TrajEditor.dlx）。
    /// 只有一个「轨迹边（边/曲线）」选择块；确定后把选中边离散成点列，
    /// 写入目标全功能加工工序的属性：
    ///   TRT_TRAJ_COUNT (Integer)
    ///   TRT_TRAJ_0..N  (String)  "x,y;x,y;..."（绝对坐标，4 位小数，只存 XY）
    /// 不建 MILL_BND 等几何组。
    /// </summary>
    public static class TrajEditorDialog
    {
        public const double ChordTol = 0.05;
        public const double AngleTol = 0.1;

        private static Session theSession;
        private static UI theUI;
        private static NXOpen.BlockStyler.BlockDialog theDialog;
        private static UIBlock edgeSelect;

        private static CamOperation targetOp;
        private static string targetName = "";
        private static string targetResolvedBy = "";
        private static bool accepted;
        private static bool written;
        private static int writtenPaths;
        private static int writtenPoints;
        private static readonly List<string> pathStrings = new List<string>();

        public static string LogPath { get; private set; }
        public static CamOperation LastTargetOperation { get { return targetOp; } }
        public static string LastTargetName { get { return targetName; } }

        static TrajEditorDialog()
        {
            try
            {
                string dir = IOPath.GetDirectoryName(typeof(TrajEditorDialog).Assembly.Location) ?? "";
                string p = IOPath.Combine(dir, "TrtBlockUiPrototype.log");
                File.AppendAllText(p, "");
                LogPath = p;
            }
            catch
            {
                LogPath = IOPath.Combine(IOPath.GetTempPath(), "TrtBlockUiPrototype.log");
            }
        }

        public static void Log(string message)
        {
            try
            {
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>显示对话框。operName 非空时（UDOP UserParams）按名字找目标工序；为空时自动找。</summary>
        public static bool Show(string operName, out string resolvedOpName)
        {
            accepted = false;
            written = false;
            writtenPaths = 0;
            writtenPoints = 0;
            pathStrings.Clear();
            targetOp = null;
            targetName = "";
            targetResolvedBy = "";
            edgeSelect = null;

            theSession = Session.GetSession();
            theUI = UI.GetUI();

            Part work = theSession.Parts.Work;
            if (work == null) throw new Exception("没有工作部件");
            CAMSetup setup = work.CAMSetup;
            if (setup == null) throw new Exception("当前部件没有 CAMSetup");

            targetOp = ResolveTarget(setup, operName, out targetResolvedBy);
            if (targetOp == null) throw new Exception("找不到全功能加工（MillUserDefined）工序");
            targetName = targetOp.Name;
            Log("----- Show start -----");
            Log("target=" + targetName + " resolvedBy=" + targetResolvedBy + " operName=" + (operName ?? "(auto)"));
            Log("existing: " + ReadExistingSummary(targetOp));

            string dir = IOPath.GetDirectoryName(typeof(TrajEditorDialog).Assembly.Location) ?? "";
            string dlxPath = IOPath.Combine(dir, "TrajEditor.dlx");
            if (!File.Exists(dlxPath)) throw new FileNotFoundException("找不到 TrajEditor.dlx", dlxPath);

            theDialog = theUI.CreateDialog(dlxPath);
            theDialog.AddInitializeHandler(new NXOpen.BlockStyler.BlockDialog.Initialize(initialize_cb));
            theDialog.AddUpdateHandler(new NXOpen.BlockStyler.BlockDialog.Update(update_cb));
            theDialog.AddApplyHandler(new NXOpen.BlockStyler.BlockDialog.Apply(apply_cb));
            theDialog.AddOkHandler(new NXOpen.BlockStyler.BlockDialog.Ok(ok_cb));
            theDialog.AddCancelHandler(new NXOpen.BlockStyler.BlockDialog.Cancel(cancel_cb));

            try
            {
                theDialog.Launch();
            }
            finally
            {
                try { if (theDialog != null) theDialog.Dispose(); } catch { }
                theDialog = null;
                edgeSelect = null;
            }

            resolvedOpName = targetName;
            Log("Show end: accepted=" + accepted + " written=" + written + " paths=" + writtenPaths + " points=" + writtenPoints);
            return accepted && written;
        }

        private static CamOperation ResolveTarget(CAMSetup setup, string operName, out string resolvedBy)
        {
            CamOperation op = null;
            resolvedBy = "";

            if (!string.IsNullOrWhiteSpace(operName))
            {
                op = FindOperation(setup, operName);
                resolvedBy = "operName";
            }
            if (op == null)
            {
                string env = Environment.GetEnvironmentVariable("TRT_PROTO_OP");
                if (!string.IsNullOrWhiteSpace(env))
                {
                    op = FindOperation(setup, env);
                    resolvedBy = "env TRT_PROTO_OP";
                }
            }
            if (op == null)
            {
                try
                {
                    CamOperation exitOp = setup.GetCamExitObject() as CamOperation;
                    if (exitOp != null) { op = exitOp; resolvedBy = "GetCamExitObject"; }
                }
                catch { }
            }
            if (op == null || !(op is MillUserDefined))
            {
                CamOperation last = null;
                foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
                {
                    CamOperation cand = o as CamOperation;
                    if (cand is MillUserDefined) last = cand;
                }
                if (last != null) { op = last; resolvedBy = "last MillUserDefined"; }
                else op = null;
            }
            return op;
        }

        private static CamOperation FindOperation(CAMSetup setup, string name)
        {
            foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
            {
                CamOperation op = o as CamOperation;
                if (op != null && op.Name == name) return op;
            }
            return null;
        }

        private static string ReadExistingSummary(CamOperation op)
        {
            string s = "";
            try { s += "TRT_TRAJ_COUNT=" + op.GetIntegerAttribute("TRT_TRAJ_COUNT"); } catch { s += "TRT_TRAJ_COUNT=(none)"; }
            try { s += " TRT_TRAJ_INFO=" + op.GetStringAttribute("TRT_TRAJ_INFO"); } catch { }
            return s;
        }

        private static void WriteAttributes(CamOperation op, int totalPoints)
        {
            string info = "BlockUI prototype; paths=" + pathStrings.Count + "; points=" + totalPoints;
            int oldCount = 0;
            try { oldCount = op.GetIntegerAttribute("TRT_TRAJ_COUNT"); } catch { }

#pragma warning disable CS0618
            for (int i = pathStrings.Count; i < oldCount; i++)
            {
                try
                {
                    op.DeleteAttributeByTypeAndTitle(NXOpen.NXObject.AttributeType.String,
                        "TRT_TRAJ_" + i.ToString(CultureInfo.InvariantCulture));
                }
                catch { }
            }
            op.SetAttribute("TRT_TRAJ_COUNT", pathStrings.Count);
            for (int i = 0; i < pathStrings.Count; i++)
                op.SetAttribute("TRT_TRAJ_" + i.ToString(CultureInfo.InvariantCulture), pathStrings[i]);
            op.SetAttribute("TRT_TRAJ_INFO", info);
#pragma warning restore CS0618

            int readCount = -1;
            try { readCount = op.GetIntegerAttribute("TRT_TRAJ_COUNT"); } catch { }
            string first = "";
            try { if (pathStrings.Count > 0) first = op.GetStringAttribute("TRT_TRAJ_0"); } catch { }
            Log("attributes written: TRT_TRAJ_COUNT=" + readCount + " TRT_TRAJ_0.len=" + (first == null ? -1 : first.Length) + " TRT_TRAJ_INFO=" + info);
        }

        // ---------------- Block Styler callbacks ----------------

        private static void initialize_cb()
        {
            try
            {
                edgeSelect = (UIBlock)theDialog.TopBlock.FindBlock("edge_select0");
                Log("initialize: edge_select0=" + (edgeSelect == null ? "NOT FOUND" : "OK"));
            }
            catch (Exception ex)
            {
                Log("initialize ERR: " + ex);
            }
        }

        private static int update_cb(UIBlock block)
        {
            return 0;
        }

        private static int apply_cb()
        {
            try
            {
                if (targetOp == null) throw new Exception("目标工序为空");
                if (edgeSelect == null) throw new Exception("找不到 edge_select0 选择块");

                PropertyList props = edgeSelect.GetProperties();
                TaggedObject[] selected = null;
                try { selected = props.GetTaggedObjectVector("SelectedObjects"); }
                finally { props.Dispose(); }
                if (selected == null || selected.Length == 0) throw new Exception("请先选择至少一条边/曲线");

                pathStrings.Clear();
                UFSession ufs = UFSession.GetUFSession();
                int totalPoints = 0;
                int index = 0;
                foreach (TaggedObject obj in selected)
                {
                    NXObject nx = obj as NXObject;
                    if (nx == null) continue;
                    if (!(nx is Edge) && !(nx is Curve))
                    {
                        Log("  skip non edge/curve: " + obj.GetType().Name);
                        continue;
                    }
                    int num = 0;
                    double[] pts = null;
                    try { ufs.Modl.AskCurvePoints(nx.Tag, ChordTol, AngleTol, 0.0, out num, out pts); }
                    catch (Exception ex) { Log("  discretize ERR tag=" + nx.Tag + ": " + ex.Message); continue; }
                    if (pts == null || num < 2) continue;

                    StringBuilder sb = new StringBuilder(num * 18);
                    for (int k = 0; k < num; k++)
                    {
                        if (k > 0) sb.Append(';');
                        sb.Append(pts[k * 3].ToString("0.####", CultureInfo.InvariantCulture));
                        sb.Append(',');
                        sb.Append(pts[k * 3 + 1].ToString("0.####", CultureInfo.InvariantCulture));
                    }
                    pathStrings.Add(sb.ToString());
                    index++;
                    string len = "";
                    Edge ee = nx as Edge;
                    if (ee != null) { try { len = " len=" + ee.GetLength().ToString("0.###"); } catch { } }
                    Log("  edge " + index + ": " + nx.GetType().Name + " #" + nx.Tag + len + " -> " + num + " pts");
                    totalPoints += num;
                }

                if (pathStrings.Count == 0) throw new Exception("没有离散出有效的边/曲线点列");

                WriteAttributes(targetOp, totalPoints);
                written = true;
                writtenPaths = pathStrings.Count;
                writtenPoints = totalPoints;
                Log("apply OK: paths=" + writtenPaths + " points=" + writtenPoints + " selected=" + selected.Length);
                return 0;
            }
            catch (Exception ex)
            {
                written = false;
                Log("apply ERR: " + ex);
                try { theUI.NXMessageBox.Show("轨迹编辑器原型", NXMessageBox.DialogType.Error, ex.Message); } catch { }
                return 1;
            }
        }

        private static int ok_cb()
        {
            int code = apply_cb();
            if (code == 0) accepted = true;
            return code;
        }

        private static int cancel_cb()
        {
            accepted = false;
            return 0;
        }
    }
}
