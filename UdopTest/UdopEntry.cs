using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using NXOpen;
using NXOpen.CAM;
using NXOpen.UF;
using TrtEngine;
using CamOperation = NXOpen.CAM.Operation;
using IOPath = System.IO.Path;

#pragma warning disable CS0618   // 旧 Get*Attribute 是实测通过的那套工序属性接口

namespace TrtUdopTest
{
    /// <summary>
    /// TRT 生产 UDOP v1（CurveTrace）：
    ///   UserParams：占位提示（参数在 TRT 主窗口设置）；
    ///   Generate：读工序属性（轨迹快照 / 加工类型 / 切削层）→ TrtEngine.Plan → UF Path 写入。
    ///
    /// v1 约束：
    ///   · 只支持 Pattern=CurveTrace（UI「轮廓」）；其他 pattern 由引擎报不支持；
    ///   · 段间/层间是直接进给连接，不抬刀、无进退刀、无安全高度，只做验证，不能上机；
    ///   · 没有 TRT_TRAJ_* 有效轨迹时明确失败，输出空刀轨；不再回退试验线；
    ///   · 失败只写 ListingWindow + TRT_UdopTest.log，不弹模态框。
    ///
    /// 工序属性（OpCreate 写入）：
    ///   TRT_PROCESS / TRT_PATTERN / TRT_STEPOVER_TYPE / TRT_STEP / TRT_CLOSED_ENTRY / TRT_OPEN_ENTRY
    ///   TRT_Z_MODE / TRT_Z_VALUES / TRT_Z0 / TRT_ZSTEP / TRT_ZCOUNT
    ///   TRT_TRAJ_COUNT / TRT_TRAJ_i / TRT_TRAJ_INFO
    /// </summary>
    public class UdopEntry
    {
        private const double ChordTol = 0.05;
        private const double AngleTol = 0.1;
        private const double StepTol = 0.0;
        private const int MaxTrajCount = 2000;
        private const string LogFileName = "TRT_UdopTest.log";

        // NX 通过 TRT_UDOP 加载本 DLL 时，TrtEngine.dll 与它在同一目录。
        // 某些 NX 加载方式不会自动探测插件目录，这里显式解析。
        static UdopEntry()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveTrtEngine;
        }

        private static Assembly ResolveTrtEngine(object sender, ResolveEventArgs args)
        {
            try
            {
                if (args.Name.StartsWith("TrtEngine,", StringComparison.OrdinalIgnoreCase))
                {
                    string dir = IOPath.GetDirectoryName(typeof(UdopEntry).Assembly.Location);
                    string path = IOPath.Combine(dir, "TrtEngine.dll");
                    if (File.Exists(path)) return Assembly.LoadFrom(path);
                }
            }
            catch { }
            return null;
        }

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
                try
                {
                    ui.NXMessageBox.Show("TRT UDOP",
                        NXMessageBox.DialogType.Information,
                        "TRT v1 的参数在 TRT 主窗口设置（工序: " + operName + "）。\n本入口仅作占位。");
                }
                catch { }
                return 0;
            }

            if (purpose == UFUdop.Purpose.Generate)
            {
                string logPath = "";
                try
                {
                    string dllDir = IOPath.GetDirectoryName(typeof(UdopEntry).Assembly.Location);
                    if (!string.IsNullOrEmpty(dllDir)) logPath = IOPath.Combine(dllDir, LogFileName);
                }
                catch { }

                try
                {
                    RunGenerate(ufs, operName, pathPtr, logPath);
                }
                catch (Exception ex)
                {
                    LogBoth(logPath, "[TRT v1][失败] 未处理异常: " + Describe(ex));
                    try
                    {
                        ufs.Path.InitToolPath(pathPtr);
                        ufs.Path.EndToolPath(pathPtr);
                    }
                    catch { }
                }
            }

            return 0;
        }

        /// <summary>
        /// 读属性 → 调 TrtEngine → 写 UF Path。所有 TrtEngine 类型只在这里使用，
        /// 保证静态构造函数先注册好 TrtEngine.dll 的程序集解析。
        /// </summary>
        private static void RunGenerate(UFSession ufs, string operName, IntPtr pathPtr, string logPath)
        {
            CamOperation op = null;
            try { op = FindOperation(operName); } catch (Exception ex) { LogBoth(logPath, "[TRT v1][失败] 查找工序异常: " + Describe(ex)); }
            if (op == null)
            {
                LogBoth(logPath, "[TRT v1][失败] 找不到工序: " + operName + "；输出空刀轨。");
                WriteEmptyPath(ufs, pathPtr, logPath);
                return;
            }

            string processText = GetString(op, "TRT_PROCESS", "MILL");
            string patternText = GetString(op, "TRT_PATTERN", "轮廓");
            string zMode = GetString(op, "TRT_Z_MODE", "ABS").Trim().ToUpperInvariant();
            string zValuesRaw = GetString(op, "TRT_Z_VALUES", "");
            double z0 = GetReal(op, "TRT_Z0", double.NaN);
            double zStep = GetReal(op, "TRT_ZSTEP", double.NaN);
            int zCount = GetInt(op, "TRT_ZCOUNT", 0);
            string closedEntry = GetString(op, "TRT_CLOSED_ENTRY", "");
            string openEntry = GetString(op, "TRT_OPEN_ENTRY", "");

            LogBoth(logPath, "[TRT v1] 工序=" + operName + "；Process=" + processText + "，Pattern=" + patternText
                + "，Z_MODE=" + zMode + "，Z_VALUES=[" + zValuesRaw + "]，Z0=" + F(z0)
                + "，ZSTEP=" + F(zStep) + "，ZCOUNT=" + zCount
                + "；进退刀参数（" + closedEntry + "/" + openEntry + "）v1 不生效。");

            ToolSpec tool = ReadTool(ufs, op, logPath);

            string adapterError = "";
            List<TrajectoryCurve> curves = new List<TrajectoryCurve>();
            int count = GetInt(op, "TRT_TRAJ_COUNT", 0);
            if (count <= 0)
            {
                adapterError = "无有效轨迹：TRT_TRAJ_COUNT 缺失或 <=0（生产 v1 不再回退试验线）";
            }
            else if (count > MaxTrajCount)
            {
                adapterError = "TRT_TRAJ_COUNT=" + count + " 超过上限 " + MaxTrajCount;
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    string attr = "TRT_TRAJ_" + i.ToString(CultureInfo.InvariantCulture);
                    string raw = GetString(op, attr, "");
                    int dropped = 0;
                    List<Point2> pts = ParsePoints(raw, out dropped);
                    if (raw.Length == 0)
                        LogBoth(logPath, "[TRT v1][警告] " + attr + " 缺失/为空，按空曲线交给引擎判断。");
                    else if (dropped > 0)
                        LogBoth(logPath, "[TRT v1][警告] " + attr + " 有 " + dropped + " 个无效点已忽略。");

                    curves.Add(new TrajectoryCurve
                    {
                        Id = attr,
                        Points = pts,
                        Reverse = false,
                        Closed = false
                    });
                }
            }

            LayerSpec layers = new LayerSpec();
            if (zMode == "INC")
            {
                layers.Mode = LayerMode.Incremental;
                layers.Z0 = z0;
                layers.ZStep = zStep;
                layers.ZCount = zCount;
            }
            else if (zMode == "ABS")
            {
                layers.Mode = LayerMode.Absolute;
                layers.ZValues = ParseZValues(zValuesRaw);
            }
            else
            {
                adapterError = "未知 TRT_Z_MODE='" + zMode + "'（只支持 ABS / INC）";
            }

            PlanResult result = null;
            if (string.IsNullOrEmpty(adapterError))
            {
                string stepType = GetString(op, "TRT_STEPOVER_TYPE", "恒定");
                var request = new PlanRequest
                {
                    SchemaVersion = 1,
                    Process = MapProcess(processText),
                    Tool = tool,
                    Curves = curves,
                    Layers = layers,
                    Params = new MachiningParams
                    {
                        Pattern = MapPattern(patternText),
                        StepoverMode = stepType.IndexOf("百分比", StringComparison.Ordinal) >= 0
                            ? StepoverMode.ToolPercent
                            : StepoverMode.Constant,
                        Stepover = GetReal(op, "TRT_STEP", 0.0),
                        ClosedEntry = EntryKind.None,
                        OpenEntry = EntryKind.None,
                        CutFeed = null,
                        PlungeFeed = null,
                        LeadFeed = null,
                        SafeClearance = 0.0
                    },
                    Options = new PlanOptions
                    {
                        DuplicateToleranceMm = 0.0001,
                        MaxMotions = 2000000,
                        // v1 行为对齐：允许层间直接连接；v1.5 安全模式改为 false。
                        AllowDirectLinkAcrossLayers = true
                    }
                };

                try
                {
                    result = new TrtPlanner().Plan(request);
                }
                catch (Exception ex)
                {
                    adapterError = "调用 TrtEngine 异常: " + Describe(ex);
                }
            }

            if (result == null || !result.Success)
            {
                if (result == null)
                {
                    LogBoth(logPath, "[TRT v1][失败] " + adapterError + "；输出空刀轨。");
                }
                else
                {
                    LogBoth(logPath, "[TRT v1][失败] 规划失败（Success=false，Motions=0）；Diagnostics：");
                    foreach (PlanDiagnostic d in result.Diagnostics) LogDiagnostic(logPath, d);
                }
                WriteEmptyPath(ufs, pathPtr, logPath);
                return;
            }

            PlanMetrics mt = result.Metrics;
            LogBoth(logPath, "[TRT v1] 规划成功：层数=" + mt.LayerCount.ToString(CultureInfo.InvariantCulture)
                + "，曲线数=" + mt.CurveCount.ToString(CultureInfo.InvariantCulture)
                + "，Cut/Link/Rapid/Total = " + F(mt.CutLength) + "/" + F(mt.LinkLength) + "/" + F(mt.RapidLength) + "/" + F(mt.TotalLength)
                + " mm，CutMove=" + mt.CutMoveCount + "，LinkMove=" + mt.LinkMoveCount + "，Motion=" + mt.MotionCount + "。");
            foreach (PlanDiagnostic d in result.Diagnostics) LogDiagnostic(logPath, d);

            bool wrote = WriteMotions(ufs, pathPtr, result, logPath);
            if (!wrote) WriteEmptyPath(ufs, pathPtr, logPath);
            else LogBoth(logPath, "[TRT v1] 完成：规划与 UF Path 写入结束（工序 " + operName + "；v1 直接连接，不能上机）。");
        }

        /// <summary>找当前工序对象：先试 NX 给的退出对象，兜底按工序名从集合里找</summary>
        private static CamOperation FindOperation(string operName)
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
                    CamOperation op = t as CamOperation;
                    if (op != null && op.Name == operName)
                    {
                        obj = op;
                        break;
                    }
                }
            }

            return obj as CamOperation;
        }

        /// <summary>读当前工序关联的刀具（v1 只记录，不参与几何规划）</summary>
        private static ToolSpec ReadTool(UFSession ufs, CamOperation op, string logPath)
        {
            var tool = new ToolSpec { Kind = ToolKind.Other, Name = "" };

            // batch 下 UF_OPER_ask_ref_cutter 会返回 0，但 op.ParentMachineTool 能正常拿到 Tool。
            try
            {
                Tool parentTool = op.ParentMachineTool as Tool;
                if (parentTool != null)
                {
                    tool.Name = parentTool.Name ?? "";
                    try
                    {
                        Part work = Session.GetSession().Parts.Work;
                        CAMSetup setup = work == null ? null : work.CAMSetup;
                        if (setup == null) throw new InvalidOperationException("没有 CAMSetup");

                        MillToolBuilder builder = null;
                        try
                        {
                            builder = setup.CAMGroupCollection.CreateMillToolBuilder(parentTool);
                            tool.Diameter = Clean(builder.TlDiameterBuilder.Value);
                            tool.CornerRadius = Clean(builder.TlCor1RadBuilder.Value);
                            tool.Length = Clean(builder.TlHeightBuilder.Value);
                        }
                        finally
                        {
                            if (builder != null) { try { builder.Destroy(); } catch { } }
                        }
                        LogBoth(logPath, "[TRT v1] 当前刀具: " + (tool.Name.Length > 0 ? tool.Name : "(无名)")
                            + "，D=" + F(tool.Diameter) + "，R=" + F(tool.CornerRadius) + "，H=" + F(tool.Length) + "（v1 仅记录）。");
                    }
                    catch (Exception ex)
                    {
                        LogBoth(logPath, "[TRT v1][警告] 读刀具几何失败（只记录名称 " + (tool.Name.Length > 0 ? tool.Name : "(无名)")
                            + "，几何按 0）：" + Describe(ex));
                    }
                    return tool;
                }
            }
            catch { }

            // 交互式环境兜底：UF 接口能拿到 cutter tag 时读取名称/几何
            try
            {
                Tag toolTag;
                ufs.Oper.AskRefCutter(op.Tag, out toolTag);
                if (Convert.ToInt32(toolTag) != 0)
                {
                    string name = "";
                    try { ufs.Obj.AskName(toolTag, out name); } catch { }
                    tool.Name = name ?? "";
                    double v;
                    try { ufs.Param.AskDoubleValue(toolTag, UFConstants.UF_PARAM_TL_DIAMETER, out v); tool.Diameter = Clean(v); } catch { }
                    try { ufs.Param.AskDoubleValue(toolTag, UFConstants.UF_PARAM_TL_COR1_RAD, out v); tool.CornerRadius = Clean(v); } catch { }
                    try { ufs.Param.AskDoubleValue(toolTag, UFConstants.UF_PARAM_TL_HEIGHT, out v); tool.Length = Clean(v); } catch { }
                    LogBoth(logPath, "[TRT v1] 当前刀具(UF): " + (tool.Name.Length > 0 ? tool.Name : "(无名)")
                        + "，D=" + F(tool.Diameter) + "，R=" + F(tool.CornerRadius) + "，H=" + F(tool.Length) + "（v1 仅记录）。");
                    return tool;
                }
            }
            catch { }

            LogBoth(logPath, "[TRT v1][警告] 工序未找到关联刀具；按 ToolKind=Other、几何 0 记录。");
            return tool;
        }

        private static double Clean(double v)
        {
            return IsFiniteNonNeg(v) ? v : 0.0;
        }

        private static List<Point2> ParsePoints(string raw, out int dropped)
        {
            var pts = new List<Point2>();
            dropped = 0;
            if (string.IsNullOrWhiteSpace(raw)) return pts;

            string[] parts = raw.Split(new[] { ';', '；', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string[] xy = part.Split(new[] { ',', '，' });
                double x, y;
                if (xy.Length >= 2
                    && double.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    && double.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                {
                    pts.Add(new Point2(x, y));
                }
                else
                {
                    dropped++;
                }
            }
            return pts;
        }

        private static IReadOnlyList<double> ParseZValues(string raw)
        {
            var vals = new List<double>();
            if (string.IsNullOrWhiteSpace(raw)) return vals;

            string[] parts = raw.Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                double v;
                if (double.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    vals.Add(v);
                else
                    vals.Add(double.NaN);   // 交给引擎报 TRT-E-LAYER-003，不静默丢弃非法层
            }
            return vals;
        }

        private static ProcessKind MapProcess(string text)
        {
            string up = (text ?? "").Trim().ToUpperInvariant();
            if (up == "WELDING" || text == "焊接") return ProcessKind.Welding;
            if (up == "ADDITIVE" || text == "增材") return ProcessKind.Additive;
            return ProcessKind.Mill;
        }

        private static PatternKind MapPattern(string text)
        {
            string t = (text ?? "").Trim();
            if (t == "上下往复" || string.Equals(t, "ZigZag", StringComparison.OrdinalIgnoreCase)) return PatternKind.ZigZag;
            if (t == "平面往复" || string.Equals(t, "Raster", StringComparison.OrdinalIgnoreCase)) return PatternKind.Raster;
            if (t == "螺旋" || string.Equals(t, "Spiral", StringComparison.OrdinalIgnoreCase)) return PatternKind.Spiral;
            if (t == "点位" || string.Equals(t, "Point", StringComparison.OrdinalIgnoreCase)) return PatternKind.Point;
            // 轮廓 / CurveTrace / 缺失 / 未知都交给 CurveTrace；未知值在日志里已经打印原值。
            return PatternKind.CurveTrace;
        }

        private static string GetString(CamOperation op, string name, string fallback)
        {
            try
            {
                string v = op.GetStringAttribute(name);
                return string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();
            }
            catch { return fallback; }
        }

        private static int GetInt(CamOperation op, string name, int fallback)
        {
            try { return op.GetIntegerAttribute(name); } catch { return fallback; }
        }

        private static double GetReal(CamOperation op, string name, double fallback)
        {
            try { return op.GetRealAttribute(name); } catch { return fallback; }
        }

        private static bool IsFiniteNonNeg(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0.0;
        }

        private static string F(double v)
        {
            if (double.IsNaN(v)) return "NaN";
            if (double.IsInfinity(v)) return v > 0 ? "+Inf" : "-Inf";
            return v.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string Describe(Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            return actual.GetType().Name + ": " + actual.Message;
        }

        /// <summary>规划失败/异常时清空刀轨（Init + End，不写任何点）</summary>
        private static void WriteEmptyPath(UFSession ufs, IntPtr pathPtr, string logPath)
        {
            try
            {
                ufs.Path.InitToolPath(pathPtr);
                ufs.Path.EndToolPath(pathPtr);
                LogBoth(logPath, "[TRT v1] 已输出空刀轨（未写任何运动）。");
            }
            catch (Exception ex)
            {
                LogBoth(logPath, "[TRT v1][失败] 清空刀轨失败: " + Describe(ex));
            }
        }

        /// <summary>把引擎 Motion 序列写成 UF Path：首条写起点，之后每条写终点（全部直线进给）</summary>
        private static bool WriteMotions(UFSession ufs, IntPtr pathPtr, PlanResult result, string logPath)
        {
            bool first = true;
            try
            {
                ufs.Path.InitToolPath(pathPtr);
                foreach (Motion m in result.Motions)
                {
                    if (first)
                    {
                        WriteLinear(ufs, pathPtr, m.Start, m.ToolAxis);
                        first = false;
                    }
                    WriteLinear(ufs, pathPtr, m.End, m.ToolAxis);
                }
                ufs.Path.EndToolPath(pathPtr);
                LogBoth(logPath, "[TRT v1] UF Path 写入：" + result.Motions.Count.ToString(CultureInfo.InvariantCulture)
                    + " 条 Motion（首点 + 每段终点；全部 MotionTypeCut，进给沿用工序）。");
                return true;
            }
            catch (Exception ex)
            {
                LogBoth(logPath, "[TRT v1][失败] 写 UF Path 失败: " + Describe(ex));
                try { ufs.Path.EndToolPath(pathPtr); } catch { }
                return false;
            }
        }

        private static void WriteLinear(UFSession ufs, IntPtr pathPtr, Point3 p, Vec3 axis)
        {
            UFPath.LinearMotion m = new UFPath.LinearMotion();
            m.feed_value = 0;
            m.type = UFPath.MotionType.MotionTypeCut;
            m.feed_unit = UFPath.FeedUnit.FeedUnitNone;
            m.tool_axis = new double[] { axis.X, axis.Y, axis.Z };
            m.position = new double[] { p.X, p.Y, p.Z };
            ufs.Path.CreateLinearMotion(pathPtr, ref m);
        }

        private static void LogDiagnostic(string logPath, PlanDiagnostic d)
        {
            string level = d.Severity == DiagnosticSeverity.Error ? "错误"
                : (d.Severity == DiagnosticSeverity.Warning ? "警告" : "信息");
            string ctx = "";
            if (d.LayerIndex.HasValue) ctx += " 层#" + d.LayerIndex.Value.ToString(CultureInfo.InvariantCulture);
            if (d.PathIndex.HasValue) ctx += " 路径#" + d.PathIndex.Value.ToString(CultureInfo.InvariantCulture);
            LogBoth(logPath, "[TRT v1][" + level + "] " + d.Code + ": " + d.Message + ctx);
        }

        private static void LogBoth(string logPath, string message)
        {
            if (!string.IsNullOrEmpty(logPath))
            {
                try
                {
                    File.AppendAllText(logPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
                }
                catch { }
            }
            try
            {
                Session sess = Session.GetSession();
                sess.ListingWindow.Open();
                sess.ListingWindow.WriteLine(message);
            }
            catch { }
        }

        public static int GetUnloadOption(string arg)
        {
            return (int)NXOpen.Session.LibraryUnloadOption.Immediately;
        }
    }
}
