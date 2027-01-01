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
    /// TRT 生产 UDOP（CurveTrace）：按工序属性 TRT_PLAN_VERSION 分派：
    ///   UserParams：占位提示（参数在 TRT 主窗口设置）；
    ///   Generate：读工序属性（轨迹快照 / 加工类型 / 切削层）→ TrtEngine.Plan → UF Path 写入。
    ///
    /// 版本（见 TRT/v1.5属性契约.md、TRT/非切削移动-v3契约.md）：
    ///   · TRT_PLAN_VERSION 缺失/&lt;=0 视为 1；1 = v1 兼容（SchemaVersion=1、EntryKind=None、feeds=null、
    ///     SafeClearance=0、AllowDirectLinkAcrossLayers=true，行为与生产 v1 一致）；
    ///   · 2 = v1.5 安全模式（SchemaVersion=2、安全抬刀/进退刀/逐运动进给、AllowDirectLinkAcrossLayers=false）；
    ///   · 3 = v3 NX 风格进退刀（SchemaVersion=3、读 TRT_ENGAGE_* / TRT_RETRACT_* 新属性填 Engage/Retract、
    ///     AllowDirectLinkAcrossLayers=false；v1.5 旧进退刀字段/参数不生效，仅保留旧 SafeClearance/进给）；
    ///   · 其他值：适配错误、日志明确、输出空刀轨。
    ///
    /// 通用约束：
    ///   · 只支持 Pattern=CurveTrace（UI「轮廓」）；其他 pattern 由引擎报不支持；
    ///   · 没有 TRT_TRAJ_* 有效轨迹时明确失败，输出空刀轨；不再回退试验线；
    ///   · 失败只写 ListingWindow + TRT_UdopTest.log，不弹模态框；
    ///   · UF Path 按 Motion.Type 写 Linear(Rapid/Cut) / Arc(整段) / Helix(整段)；
    ///     未知类型或缺失/非法 ArcSpec 直接报错并输出空刀轨，禁止降级为直线。
    ///
    /// 工序属性（OpCreate 写入）：
    ///   TRT_PROCESS / TRT_PATTERN / TRT_STEPOVER_TYPE / TRT_STEP / TRT_CLOSED_ENTRY / TRT_OPEN_ENTRY
    ///   TRT_Z_MODE / TRT_Z_VALUES / TRT_Z0 / TRT_ZSTEP / TRT_ZCOUNT
    ///   TRT_TRAJ_COUNT / TRT_TRAJ_i / TRT_TRAJ_INFO
    ///   v1.5：TRT_PLAN_VERSION / TRT_SAFE_CLEARANCE / TRT_HELIX_RADIUS / TRT_HELIX_PITCH /
    ///         TRT_RAMP_ANGLE / TRT_ARC_RADIUS / TRT_LEAD_IN_LENGTH / TRT_CUT_FEED / TRT_PLUNGE_FEED / TRT_LEAD_FEED
    ///   v3：TRT_ENGAGE_CLOSED / TRT_ENGAGE_OPEN / TRT_ENGAGE_HELIX_DIAMETER(_UNIT) / TRT_ENGAGE_RAMP_ANGLE /
    ///       TRT_ENGAGE_HEIGHT / TRT_ENGAGE_HEIGHT_FROM / TRT_ENGAGE_ARC_RADIUS(_UNIT) / TRT_ENGAGE_ARC_ANGLE /
    ///       TRT_ENGAGE_LEAD_LENGTH(_UNIT) / TRT_RETRACT_TYPE / TRT_RETRACT_FINAL_TYPE / TRT_RETRACT_LENGTH(_UNIT) /
    ///       TRT_RETRACT_ARC_RADIUS(_UNIT) / TRT_RETRACT_ARC_ANGLE（另用旧 TRT_SAFE_CLEARANCE / TRT_CUT_FEED / TRT_PLUNGE_FEED / TRT_LEAD_FEED）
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
                        "TRT v1/v1.5/v3 的参数在 TRT 主窗口设置（工序: " + operName + "）。\n本入口仅作占位。");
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
                    LogBoth(logPath, "[TRT][失败] 未处理异常: " + Describe(ex));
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
            try { op = FindOperation(operName); } catch (Exception ex) { LogBoth(logPath, "[TRT][失败] 查找工序异常: " + Describe(ex)); }
            if (op == null)
            {
                LogBoth(logPath, "[TRT][失败] 找不到工序: " + operName + "；输出空刀轨。");
                WriteEmptyPath(ufs, pathPtr, logPath, 0);
                return;
            }

            // 版本契约：缺失/<=0 → 1（v1 兼容）；1 → v1 行为；2 → v1.5 安全模式；3 → v3 NX 风格进退刀；其他值报错并输出空刀轨。
            int planVersion = GetInt(op, "TRT_PLAN_VERSION", 1);
            if (planVersion <= 0) planVersion = 1;
            string tag = VerTag(planVersion);
            if (planVersion != 1 && planVersion != 2 && planVersion != 3)
            {
                LogBoth(logPath, "[TRT][错误] 不支持的 TRT_PLAN_VERSION=" + planVersion.ToString(CultureInfo.InvariantCulture)
                    + "（只支持 1=v1 旧版兼容 / 2=v1.5 安全模式 / 3=v3 NX 风格进退刀；缺失或 <=0 视为 1）；输出空刀轨。");
                WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                return;
            }

            string processText = GetString(op, "TRT_PROCESS", "MILL");
            string patternText = GetString(op, "TRT_PATTERN", "轮廓");
            string zMode = GetString(op, "TRT_Z_MODE", "ABS").Trim().ToUpperInvariant();
            string zValuesRaw = GetString(op, "TRT_Z_VALUES", "");
            double z0 = GetReal(op, "TRT_Z0", double.NaN);
            double zStep = GetReal(op, "TRT_ZSTEP", double.NaN);
            int zCount = GetInt(op, "TRT_ZCOUNT", 0);
            string zTermRaw = GetString(op, "TRT_Z_TERM", "");
            string closedEntry = GetString(op, "TRT_CLOSED_ENTRY", "");
            string openEntry = GetString(op, "TRT_OPEN_ENTRY", "");

            // v1 兼容默认值：v1 不读 v1.5 参数，保持 EntryKind=None、feeds=null、SafeClearance=0。
            EntryKind closedKind = EntryKind.None;
            EntryKind openKind = EntryKind.None;
            double safeClearance = 0.0;
            double helixRadius = 5.0;
            double helixPitch = 5.0;
            double rampAngle = 30.0;
            double arcRadius = 5.0;
            double leadInLength = 5.0;
            double? cutFeed = null;
            double? plungeFeed = null;
            double? leadFeed = null;
            EngageSpec v3Engage = null;
            RetractSpec v3Retract = null;

            if (planVersion == 2)
            {
                safeClearance = GetReal(op, "TRT_SAFE_CLEARANCE", 10.0);
                helixRadius = GetReal(op, "TRT_HELIX_RADIUS", 5.0);
                helixPitch = GetReal(op, "TRT_HELIX_PITCH", 5.0);
                rampAngle = GetReal(op, "TRT_RAMP_ANGLE", 30.0);
                arcRadius = GetReal(op, "TRT_ARC_RADIUS", 5.0);
                leadInLength = GetReal(op, "TRT_LEAD_IN_LENGTH", 5.0);
                double cutRaw = GetReal(op, "TRT_CUT_FEED", 0.0);
                double plungeRaw = GetReal(op, "TRT_PLUNGE_FEED", 0.0);
                double leadRaw = GetReal(op, "TRT_LEAD_FEED", 0.0);
                cutFeed = cutRaw > 0.0 ? (double?)cutRaw : null;
                plungeFeed = plungeRaw > 0.0 ? (double?)plungeRaw : null;
                leadFeed = leadRaw > 0.0 ? (double?)leadRaw : null;

                if (!TryMapClosedEntry(closedEntry, out closedKind))
                {
                    LogBoth(logPath, tag + "[错误] TRT_CLOSED_ENTRY='" + closedEntry
                        + "' 无法映射（仅支持 螺旋/Helix→Helix、插削/Plunge→Plunge、沿形状斜进刀/斜进刀/Ramp→Ramp，空→Helix）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapOpenEntry(openEntry, out openKind))
                {
                    LogBoth(logPath, tag + "[错误] TRT_OPEN_ENTRY='" + openEntry
                        + "' 无法映射（仅支持 圆弧/Arc→Arc、线性/Linear→Linear、插削/Plunge→Plunge，空→Arc）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }

                LogBoth(logPath, tag + " 工序=" + operName + "；PlanVersion=" + planVersion.ToString(CultureInfo.InvariantCulture)
                    + "（v1.5 安全模式，SchemaVersion=2，AllowDirectLinkAcrossLayers=false）；Process=" + processText + "，Pattern=" + patternText
                    + "，Z_MODE=" + zMode + "，Z_VALUES=[" + zValuesRaw + "]，Z0=" + F(z0)
                    + "，ZSTEP=" + F(zStep) + "，ZCOUNT=" + zCount + "。");
                LogBoth(logPath, tag + " 进退刀映射：TRT_CLOSED_ENTRY='" + closedEntry + "'→" + closedKind
                    + "，TRT_OPEN_ENTRY='" + openEntry + "'→" + openKind
                    + "；参数：SafeClearance=" + F(safeClearance) + "，HelixRadius=" + F(helixRadius) + "，HelixPitch=" + F(helixPitch)
                    + "，RampAngle=" + F(rampAngle) + "，ArcRadius=" + F(arcRadius) + "，LeadInLength=" + F(leadInLength)
                    + "；进给：CutFeed=" + FeedText(cutFeed) + "，PlungeFeed=" + FeedText(plungeFeed) + "，LeadFeed=" + FeedText(leadFeed)
                    + "（null=沿用 NX 工序进给）。");
            }
            else if (planVersion == 3)
            {
                // v3（NX 风格进退刀）：安全高度/进给沿用旧属性；进退刀读 TRT_ENGAGE_* / TRT_RETRACT_* 新属性（缺失用契约默认值）。
                safeClearance = GetReal(op, "TRT_SAFE_CLEARANCE", 10.0);
                double cutRaw = GetReal(op, "TRT_CUT_FEED", 0.0);
                double plungeRaw = GetReal(op, "TRT_PLUNGE_FEED", 0.0);
                double leadRaw = GetReal(op, "TRT_LEAD_FEED", 0.0);
                cutFeed = cutRaw > 0.0 ? (double?)cutRaw : null;
                plungeFeed = plungeRaw > 0.0 ? (double?)plungeRaw : null;
                leadFeed = leadRaw > 0.0 ? (double?)leadRaw : null;

                string engageClosedRaw = GetString(op, "TRT_ENGAGE_CLOSED", "螺旋");
                string engageOpenRaw = GetString(op, "TRT_ENGAGE_OPEN", "圆弧");
                string heightFromRaw = GetString(op, "TRT_ENGAGE_HEIGHT_FROM", "前一层");
                string retractTypeRaw = GetString(op, "TRT_RETRACT_TYPE", "与进刀相同");
                string retractFinalRaw = GetString(op, "TRT_RETRACT_FINAL_TYPE", "与退刀相同");
                string helixDiameterUnitRaw = GetString(op, "TRT_ENGAGE_HELIX_DIAMETER_UNIT", "TOOL_PERCENT");
                string arcRadiusUnitRaw = GetString(op, "TRT_ENGAGE_ARC_RADIUS_UNIT", "TOOL_PERCENT");
                string leadLengthUnitRaw = GetString(op, "TRT_ENGAGE_LEAD_LENGTH_UNIT", "MM");
                string retractLengthUnitRaw = GetString(op, "TRT_RETRACT_LENGTH_UNIT", "MM");
                string retractArcRadiusUnitRaw = GetString(op, "TRT_RETRACT_ARC_RADIUS_UNIT", "TOOL_PERCENT");

                double helixDiameter = GetReal(op, "TRT_ENGAGE_HELIX_DIAMETER", 90.0);
                double rampAngleDeg = GetReal(op, "TRT_ENGAGE_RAMP_ANGLE", 15.0);
                double engageHeight = GetReal(op, "TRT_ENGAGE_HEIGHT", 3.0);
                double engageArcRadius = GetReal(op, "TRT_ENGAGE_ARC_RADIUS", 50.0);
                double engageArcAngleDeg = GetReal(op, "TRT_ENGAGE_ARC_ANGLE", 90.0);
                double engageLeadLength = GetReal(op, "TRT_ENGAGE_LEAD_LENGTH", 5.0);
                double retractLength = GetReal(op, "TRT_RETRACT_LENGTH", 5.0);
                double retractArcRadius = GetReal(op, "TRT_RETRACT_ARC_RADIUS", 50.0);
                double retractArcAngleDeg = GetReal(op, "TRT_RETRACT_ARC_ANGLE", 90.0);

                EngageKind v3ClosedKind;
                EngageKind v3OpenKind;
                HeightFromKind v3HeightFrom;
                RetractKind v3RetractKind;
                FinalRetractKind v3FinalRetractKind;
                ValueUnit helixDiameterUnit;
                ValueUnit arcRadiusUnit;
                ValueUnit leadLengthUnit;
                ValueUnit retractLengthUnit;
                ValueUnit retractArcRadiusUnit;

                // 类型/单位字符串严格按契约 §5 映射（中英兼容；未知值不静默降级，明确报错并输出空刀轨）。
                if (!TryMapEngageClosed(engageClosedRaw, out v3ClosedKind))
                {
                    LogBoth(logPath, tag + "[错误] TRT_ENGAGE_CLOSED='" + engageClosedRaw
                        + "' 无法映射（仅支持 与开放区域相同/SameAsOpen、螺旋/Helix、沿形状斜进刀/斜进刀/RampOnShape/Ramp、插削/Plunge、无/None；缺失→螺旋）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapEngageOpen(engageOpenRaw, out v3OpenKind))
                {
                    LogBoth(logPath, tag + "[错误] TRT_ENGAGE_OPEN='" + engageOpenRaw
                        + "' 无法映射（仅支持 与封闭区域相同/SameAsClosed、线性/Linear、线性-相对于切削/LinearRelativeToCut/LinearRelative、圆弧/Arc、无/None；缺失→圆弧）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapHeightFrom(heightFromRaw, out v3HeightFrom))
                {
                    LogBoth(logPath, tag + "[错误] TRT_ENGAGE_HEIGHT_FROM='" + heightFromRaw
                        + "' 无法映射（仅支持 当前层/Current/CURRENT、前一层/Previous/PREVIOUS；缺失→前一层）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapRetractKind(retractTypeRaw, out v3RetractKind))
                {
                    LogBoth(logPath, tag + "[错误] TRT_RETRACT_TYPE='" + retractTypeRaw
                        + "' 无法映射（仅支持 与进刀相同/SameAsEngage、线性/Linear、圆弧/Arc、抬刀/Lift；缺失→与进刀相同）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapFinalRetractKind(retractFinalRaw, out v3FinalRetractKind))
                {
                    LogBoth(logPath, tag + "[错误] TRT_RETRACT_FINAL_TYPE='" + retractFinalRaw
                        + "' 无法映射（仅支持 与退刀相同/SameAsRetract、抬刀/Lift；缺失→与退刀相同）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapValueUnit(helixDiameterUnitRaw, ValueUnit.ToolPercent, out helixDiameterUnit))
                {
                    LogBoth(logPath, tag + "[错误] TRT_ENGAGE_HELIX_DIAMETER_UNIT='" + helixDiameterUnitRaw
                        + "' 无法映射（仅支持 MM/mm/毫米、TOOL_PERCENT/刀具%/%/ToolPercent；缺失→TOOL_PERCENT）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapValueUnit(arcRadiusUnitRaw, ValueUnit.ToolPercent, out arcRadiusUnit))
                {
                    LogBoth(logPath, tag + "[错误] TRT_ENGAGE_ARC_RADIUS_UNIT='" + arcRadiusUnitRaw
                        + "' 无法映射（仅支持 MM/mm/毫米、TOOL_PERCENT/刀具%/%/ToolPercent；缺失→TOOL_PERCENT）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapValueUnit(leadLengthUnitRaw, ValueUnit.Millimeter, out leadLengthUnit))
                {
                    LogBoth(logPath, tag + "[错误] TRT_ENGAGE_LEAD_LENGTH_UNIT='" + leadLengthUnitRaw
                        + "' 无法映射（仅支持 MM/mm/毫米、TOOL_PERCENT/刀具%/%/ToolPercent；缺失→MM）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapValueUnit(retractLengthUnitRaw, ValueUnit.Millimeter, out retractLengthUnit))
                {
                    LogBoth(logPath, tag + "[错误] TRT_RETRACT_LENGTH_UNIT='" + retractLengthUnitRaw
                        + "' 无法映射（仅支持 MM/mm/毫米、TOOL_PERCENT/刀具%/%/ToolPercent；缺失→MM）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }
                if (!TryMapValueUnit(retractArcRadiusUnitRaw, ValueUnit.ToolPercent, out retractArcRadiusUnit))
                {
                    LogBoth(logPath, tag + "[错误] TRT_RETRACT_ARC_RADIUS_UNIT='" + retractArcRadiusUnitRaw
                        + "' 无法映射（仅支持 MM/mm/毫米、TOOL_PERCENT/刀具%/%/ToolPercent；缺失→TOOL_PERCENT）；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }

                if (!IsFinite(safeClearance) || !IsFinite(cutRaw) || !IsFinite(plungeRaw) || !IsFinite(leadRaw)
                    || !IsFinite(helixDiameter) || !IsFinite(rampAngleDeg) || !IsFinite(engageHeight)
                    || !IsFinite(engageArcRadius) || !IsFinite(engageArcAngleDeg) || !IsFinite(engageLeadLength)
                    || !IsFinite(retractLength) || !IsFinite(retractArcRadius) || !IsFinite(retractArcAngleDeg))
                {
                    LogBoth(logPath, tag + "[错误] v3 数值属性含 NaN/Infinity：SafeClearance=" + F(safeClearance)
                        + "，CutFeed=" + F(cutRaw) + "，PlungeFeed=" + F(plungeRaw) + "，LeadFeed=" + F(leadRaw)
                        + "，HelixDiameter=" + F(helixDiameter) + "，RampAngle=" + F(rampAngleDeg) + "，Height=" + F(engageHeight)
                        + "，ArcRadius=" + F(engageArcRadius) + "，ArcAngle=" + F(engageArcAngleDeg) + "，LeadLength=" + F(engageLeadLength)
                        + "，RetractLength=" + F(retractLength) + "，RetractArcRadius=" + F(retractArcRadius)
                        + "，RetractArcAngle=" + F(retractArcAngleDeg) + "；输出空刀轨。");
                    WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                    return;
                }

                v3Engage = new EngageSpec
                {
                    Closed = v3ClosedKind,
                    Open = v3OpenKind,
                    HelixDiameter = helixDiameter,
                    HelixDiameterUnit = helixDiameterUnit,
                    RampAngleDeg = rampAngleDeg,
                    Height = engageHeight,
                    HeightFrom = v3HeightFrom,
                    ArcRadius = engageArcRadius,
                    ArcRadiusUnit = arcRadiusUnit,
                    ArcAngleDeg = engageArcAngleDeg,
                    LeadLength = engageLeadLength,
                    LeadLengthUnit = leadLengthUnit
                };
                v3Retract = new RetractSpec
                {
                    Type = v3RetractKind,
                    FinalType = v3FinalRetractKind,
                    Length = retractLength,
                    LengthUnit = retractLengthUnit,
                    ArcRadius = retractArcRadius,
                    ArcRadiusUnit = retractArcRadiusUnit,
                    ArcAngleDeg = retractArcAngleDeg
                };

                LogBoth(logPath, tag + " 工序=" + operName + "；PlanVersion=" + planVersion.ToString(CultureInfo.InvariantCulture)
                    + "（v3 NX 风格进退刀，SchemaVersion=3，AllowDirectLinkAcrossLayers=false）；Process=" + processText + "，Pattern=" + patternText
                    + "，Z_MODE=" + zMode + "，Z_VALUES=[" + zValuesRaw + "]，Z0=" + F(z0)
                    + "，ZSTEP=" + F(zStep) + "，ZCOUNT=" + zCount + "。");
                LogBoth(logPath, tag + " v3 Engage：TRT_ENGAGE_CLOSED='" + engageClosedRaw + "'→" + v3ClosedKind
                    + "，TRT_ENGAGE_OPEN='" + engageOpenRaw + "'→" + v3OpenKind
                    + "，HelixDiameter=" + F(helixDiameter) + "/" + UnitText(helixDiameterUnit)
                    + "，RampAngle=" + F(rampAngleDeg) + "°，Height=" + F(engageHeight) + "mm"
                    + "，HeightFrom='" + heightFromRaw + "'→" + v3HeightFrom
                    + "，ArcRadius=" + F(engageArcRadius) + "/" + UnitText(arcRadiusUnit)
                    + "，ArcAngle=" + F(engageArcAngleDeg) + "°，LeadLength=" + F(engageLeadLength) + "/" + UnitText(leadLengthUnit) + "。");
                LogBoth(logPath, tag + " v3 Retract：TRT_RETRACT_TYPE='" + retractTypeRaw + "'→" + v3RetractKind
                    + "，TRT_RETRACT_FINAL_TYPE='" + retractFinalRaw + "'→" + v3FinalRetractKind
                    + "，Length=" + F(retractLength) + "/" + UnitText(retractLengthUnit)
                    + "，ArcRadius=" + F(retractArcRadius) + "/" + UnitText(retractArcRadiusUnit)
                    + "，ArcAngle=" + F(retractArcAngleDeg) + "°。");
                LogBoth(logPath, tag + " v3 进给/安全：SafeClearance=" + F(safeClearance)
                    + "，CutFeed=" + FeedText(cutFeed) + "，PlungeFeed=" + FeedText(plungeFeed) + "，LeadFeed=" + FeedText(leadFeed)
                    + "（null=沿用 NX 工序进给）。");
            }
            else
            {
                LogBoth(logPath, tag + " 工序=" + operName + "；PlanVersion=" + planVersion.ToString(CultureInfo.InvariantCulture)
                    + "（v1 兼容，SchemaVersion=1）；Process=" + processText + "，Pattern=" + patternText
                    + "，Z_MODE=" + zMode + "，Z_VALUES=[" + zValuesRaw + "]，Z0=" + F(z0)
                    + "，ZSTEP=" + F(zStep) + "，ZCOUNT=" + zCount
                    + "；进退刀参数（" + closedEntry + "/" + openEntry + "）v1 不生效；v1.5 参数与进给忽略（EntryKind=None，feeds=null，SafeClearance=0，AllowDirectLinkAcrossLayers=true）。");
            }

            ToolSpec tool = ReadTool(ufs, op, logPath, planVersion);

            string adapterError = "";
            List<TrajectoryCurve> curves = new List<TrajectoryCurve>();
            // 刀具侧（TRT_TOOL_SIDE：开=刀具中心压线；左侧/右侧=按刀具半径整体偏移）
            string toolSideRaw = GetString(op, "TRT_TOOL_SIDE", "开");
            string toolSide = toolSideRaw switch
            {
                "左侧" or "Left" => "左侧",
                "右侧" or "Right" => "右侧",
                _ => "开"
            };
            double sideOffset = toolSide == "开" ? 0.0 : tool.Diameter / 2.0;
            if (sideOffset > 0)
                LogBoth(logPath, tag + " 刀具侧=" + toolSide + "，轨迹整体偏移 R=" + F(sideOffset) + " mm（沿线的法向，按刀具半径）");
            else if (!string.IsNullOrWhiteSpace(toolSideRaw))
                LogBoth(logPath, tag + " 刀具侧=开（刀具中心压线，无偏置）");

            // 径向分层（附加刀路）：TRT_RADIAL_PASSES / TRT_RADIAL_STEP / TRT_RADIAL_DIR
            // 缺省 = 0 道附加刀路 → 行为与之前完全一致（v1/v1.5/v3 基线不变）。
            int radialPasses = GetInt(op, "TRT_RADIAL_PASSES", 0);
            double radialStep = GetReal(op, "TRT_RADIAL_STEP", 0.0);
            string radialDirRaw = GetString(op, "TRT_RADIAL_DIR", "左").Trim();
            bool radialToLeft = !radialDirRaw.Equals("右", StringComparison.Ordinal)
                                && !radialDirRaw.Equals("Right", StringComparison.OrdinalIgnoreCase);
            if (radialPasses > 0)
                LogBoth(logPath, tag + " 径向分层：附加刀路 " + radialPasses + " 道，步距 " + F(radialStep)
                    + " mm，方向 " + (radialToLeft ? "左" : "右") + "（相对基准轨迹等距偏置）。");
            else if (!string.IsNullOrWhiteSpace(radialDirRaw))
                LogBoth(logPath, tag + " 径向分层：附加刀路 0 道（不启用）。");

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
                    if (sideOffset > 0 && pts.Count >= 2)
                        pts = OffsetTrajectoryPoints(pts, sideOffset, toolSide == "左侧");
                    if (raw.Length == 0)
                        LogBoth(logPath, tag + "[警告] " + attr + " 缺失/为空，按空曲线交给引擎判断。");
                    else if (dropped > 0)
                        LogBoth(logPath, tag + "[警告] " + attr + " 有 " + dropped + " 个无效点已忽略。");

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
                // 增量 + Z 终止（新）：起始 Z→终止 Z 自动分层（起始>终止向下，反之向上），
                // 余量压到终止 Z，Z 保留 3 位小数；TRT_Z_TERM 为空时沿用旧的 起始+每层深度+层数。
                double zTerm = double.NaN;
                if (!string.IsNullOrWhiteSpace(zTermRaw))
                {
                    if (!double.TryParse(zTermRaw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out zTerm)
                        || !IsFinite(zTerm))
                    {
                        adapterError = "TRT_Z_TERM='" + zTermRaw + "' 不是有效数字";
                    }
                    else
                    {
                        string zErr = "";
                        List<double> termLayers = BuildTermZList(z0, zTerm, zStep, out zErr);
                        if (termLayers == null) adapterError = zErr;
                        else
                        {
                            layers.Mode = LayerMode.Absolute;
                            layers.ZValues = termLayers;
                            bool down = Math.Round(z0, 3, MidpointRounding.AwayFromZero)
                                > Math.Round(zTerm, 3, MidpointRounding.AwayFromZero);
                            string zListText = "";
                            for (int zi = 0; zi < termLayers.Count; zi++)
                            {
                                if (zi > 0) zListText += ",";
                                zListText += termLayers[zi].ToString("0.###", CultureInfo.InvariantCulture);
                            }
                            LogBoth(logPath, tag + " 增量分层(起始→终止)：" + (down ? "向下" : "向上")
                                + " 起始Z=" + F(Math.Round(z0, 3, MidpointRounding.AwayFromZero))
                                + " 终止Z=" + F(Math.Round(zTerm, 3, MidpointRounding.AwayFromZero))
                                + " 每层深度=" + F(Math.Round(Math.Abs(zStep), 3, MidpointRounding.AwayFromZero))
                                + " → " + termLayers.Count + " 层（余量压到终止，Z 保留3位小数）：" + zListText);
                        }
                    }
                }
                else
                {
                    layers.Mode = LayerMode.Incremental;
                    layers.Z0 = z0;
                    layers.ZStep = zStep;
                    layers.ZCount = zCount;
                }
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
                var machiningParams = new MachiningParams
                {
                    Pattern = MapPattern(patternText),
                    StepoverMode = stepType.IndexOf("百分比", StringComparison.Ordinal) >= 0
                        ? StepoverMode.ToolPercent
                        : StepoverMode.Constant,
                    Stepover = GetReal(op, "TRT_STEP", 0.0),
                    ClosedEntry = closedKind,
                    OpenEntry = openKind,
                    CutFeed = cutFeed,
                    PlungeFeed = plungeFeed,
                    LeadFeed = leadFeed,
                    SafeClearance = safeClearance,
                    HelixRadius = helixRadius,
                    HelixPitch = helixPitch,
                    RampAngleDeg = rampAngle,
                    ArcRadius = arcRadius,
                    LeadInLength = leadInLength,
                    // 径向分层（附加刀路）：只对 CurveTrace 生效；道次数 0 = 不启用
                    Radial = new RadialSpec
                    {
                        PassCount = radialPasses,
                        Step = radialStep,
                        ToLeft = radialToLeft
                    }
                };
                if (planVersion == 3)
                {
                    // v3：新契约进退刀（v1/v2 不设置，保持 MachiningParams 默认实例，引擎不读）。
                    machiningParams.Engage = v3Engage;
                    machiningParams.Retract = v3Retract;
                }

                var request = new PlanRequest
                {
                    SchemaVersion = planVersion,
                    Process = MapProcess(processText),
                    Tool = tool,
                    Curves = curves,
                    Layers = layers,
                    Params = machiningParams,
                    Options = new PlanOptions
                    {
                        DuplicateToleranceMm = 0.0001,
                        MaxMotions = 2000000,
                        // v1 行为对齐：允许层间直接连接；v1.5 / v3 必须 false（改为抬刀 + Rapid + 进退刀）。
                        AllowDirectLinkAcrossLayers = planVersion == 1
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
                    LogBoth(logPath, tag + "[失败] " + adapterError + "；输出空刀轨。");
                }
                else
                {
                    LogBoth(logPath, tag + "[失败] 规划失败（Success=false，Motions=0）；Diagnostics：");
                    foreach (PlanDiagnostic d in result.Diagnostics) LogDiagnostic(logPath, d, planVersion);
                }
                WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
                return;
            }

            PlanMetrics mt = result.Metrics;
            if (planVersion == 1)
            {
                LogBoth(logPath, tag + " 规划成功：层数=" + mt.LayerCount.ToString(CultureInfo.InvariantCulture)
                    + "，曲线数=" + mt.CurveCount.ToString(CultureInfo.InvariantCulture)
                    + "，Cut/Link/Rapid/Total = " + F(mt.CutLength) + "/" + F(mt.LinkLength) + "/" + F(mt.RapidLength) + "/" + F(mt.TotalLength)
                    + " mm，CutMove=" + mt.CutMoveCount + "，LinkMove=" + mt.LinkMoveCount + "，Motion=" + mt.MotionCount + "。");
            }
            else
            {
                LogBoth(logPath, tag + " 规划成功：层数=" + mt.LayerCount.ToString(CultureInfo.InvariantCulture)
                    + "，曲线数=" + mt.CurveCount.ToString(CultureInfo.InvariantCulture)
                    + "，Cut/Link/Rapid/Total = " + F(mt.CutLength) + "/" + F(mt.LinkLength) + "/" + F(mt.RapidLength) + "/" + F(mt.TotalLength)
                    + " mm，CutMove=" + mt.CutMoveCount + "，LinkMove=" + mt.LinkMoveCount + "，RapidMove=" + mt.RapidMoveCount
                    + "，Motion=" + mt.MotionCount + "。");
            }
            foreach (PlanDiagnostic d in result.Diagnostics) LogDiagnostic(logPath, d, planVersion);

            bool wrote = WriteMotions(ufs, pathPtr, result, logPath, planVersion);
            if (!wrote) WriteEmptyPath(ufs, pathPtr, logPath, planVersion);
            else LogBoth(logPath, tag + " 完成：规划与 UF Path 写入结束（工序 " + operName
                + (planVersion == 1 ? "；v1 直接连接，不能上机）。"
                    : (planVersion == 3 ? "；v3 NX 风格进退刀，仍需 NX 仿真/试切确认）。" : "；v1.5 安全模式，仍需 NX 仿真/试切确认）。")));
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

        /// <summary>读当前工序关联的刀具（只记录，不参与几何规划）</summary>
        private static ToolSpec ReadTool(UFSession ufs, CamOperation op, string logPath, int planVersion)
        {
            string tag = VerTag(planVersion);
            string toolNote = planVersion == 1 ? "（v1 仅记录）" : (planVersion == 3 ? "（v3 仅记录）" : "（v1.5 仅记录）");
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
                        LogBoth(logPath, tag + " 当前刀具: " + (tool.Name.Length > 0 ? tool.Name : "(无名)")
                            + "，D=" + F(tool.Diameter) + "，R=" + F(tool.CornerRadius) + "，H=" + F(tool.Length) + toolNote + "。");
                    }
                    catch (Exception ex)
                    {
                        LogBoth(logPath, tag + "[警告] 读刀具几何失败（只记录名称 " + (tool.Name.Length > 0 ? tool.Name : "(无名)")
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
                    LogBoth(logPath, tag + " 当前刀具(UF): " + (tool.Name.Length > 0 ? tool.Name : "(无名)")
                        + "，D=" + F(tool.Diameter) + "，R=" + F(tool.CornerRadius) + "，H=" + F(tool.Length) + toolNote + "。");
                    return tool;
                }
            }
            catch { }

            LogBoth(logPath, tag + "[警告] 工序未找到关联刀具；按 ToolKind=Other、几何 0 记录。");
            return tool;
        }

        private static double Clean(double v)
        {
            return IsFiniteNonNeg(v) ? v : 0.0;
        }

        /// <summary>
        /// 全功能加工增量 + Z 终止：从 start 到 end 自动分层。
        /// 方向：start &gt; end 向下，反之向上；层间距 = |start-end| / round(|start-end|/step)（保留 3 位小数），
        /// 最后一层压到终止 Z（精确 = end）；Z 全部保留 3 位小数。返回的列表按 start → end 顺序。
        /// </summary>
        private static List<double> BuildTermZList(double start, double end, double step, out string error)
        {
            error = "";
            var list = new List<double>();
            if (!IsFinite(start) || !IsFinite(end) || !IsFinite(step))
            {
                error = "Z 起始/终止/每层深度必须为有效数字";
                return null;
            }
            double s = Math.Round(start, 3, MidpointRounding.AwayFromZero);
            double e = Math.Round(end, 3, MidpointRounding.AwayFromZero);
            double st = Math.Round(Math.Abs(step), 3, MidpointRounding.AwayFromZero);
            if (st <= 0.0005)
            {
                error = "每层深度必须大于 0（保留3位小数后不能为0）";
                return null;
            }
            double dist = Math.Abs(s - e);
            if (dist < 0.0005) { list.Add(s); return list; }   // 起止相同 → 单层
            int n = (int)Math.Round(dist / st, MidpointRounding.AwayFromZero);
            if (n < 1) n = 1;
            double per = Math.Round(dist / n, 3, MidpointRounding.AwayFromZero);
            if (per <= 0.0005) per = st;
            bool down = s > e;
            list.Add(s);
            for (int k = 1; k < n; k++)
            {
                double z = Math.Round(s + (down ? -1 : 1) * k * per, 3, MidpointRounding.AwayFromZero);
                if ((down && z <= e) || (!down && z >= e)) break;   // 防止四舍五入后越过终止
                list.Add(z);
            }
            if (Math.Abs(list[list.Count - 1] - e) > 0.0005) list.Add(e);   // 最后层压到终止 Z
            return list;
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

        /// <summary>
        /// 把轨迹点列整体向线的左侧/右侧平移 radius（每点沿局部切向的法向）。
        /// 左=前进方向左侧（法向 (-dy,dx)）；右=反向。开=0 时不调用。
        /// 直线平移长度不变；尖角处相邻段法向可能轻微自交，属预期近似。
        /// </summary>
        private static List<Point2> OffsetTrajectoryPoints(List<Point2> pts, double radius, bool toLeft)
        {
            var result = new List<Point2>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                double dx, dy;
                if (i == 0) { dx = pts[1].X - pts[0].X; dy = pts[1].Y - pts[0].Y; }
                else if (i == pts.Count - 1) { dx = pts[i].X - pts[i - 1].X; dy = pts[i].Y - pts[i - 1].Y; }
                else { dx = pts[i + 1].X - pts[i - 1].X; dy = pts[i + 1].Y - pts[i - 1].Y; }
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-12) { result.Add(pts[i]); continue; }
                double nx = -dy / len, ny = dx / len;
                if (!toLeft) { nx = -nx; ny = -ny; }
                result.Add(new Point2(pts[i].X + nx * radius, pts[i].Y + ny * radius));
            }
            return result;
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

        /// <summary>日志版本前缀：1 → [TRT v1]，2 → [TRT v1.5]，3 → [TRT v3]，其他（未知版本）→ [TRT]</summary>
        private static string VerTag(int planVersion)
        {
            if (planVersion == 2) return "[TRT v1.5]";
            if (planVersion == 1) return "[TRT v1]";
            if (planVersion == 3) return "[TRT v3]";
            return "[TRT]";
        }

        /// <summary>v1.5 封闭进刀映射（空→Helix；未知返回 false，由调用方报错并输出空刀轨）</summary>
        private static bool TryMapClosedEntry(string raw, out EntryKind kind)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0 || t == "螺旋" || string.Equals(t, "Helix", StringComparison.OrdinalIgnoreCase))
            {
                kind = EntryKind.Helix;
                return true;
            }
            if (t == "插削" || string.Equals(t, "Plunge", StringComparison.OrdinalIgnoreCase))
            {
                kind = EntryKind.Plunge;
                return true;
            }
            if (t == "沿形状斜进刀" || t == "斜进刀" || string.Equals(t, "Ramp", StringComparison.OrdinalIgnoreCase))
            {
                kind = EntryKind.Ramp;
                return true;
            }
            kind = EntryKind.None;
            return false;
        }

        /// <summary>v1.5 开放进刀映射（空→Arc；未知返回 false，由调用方报错并输出空刀轨）</summary>
        private static bool TryMapOpenEntry(string raw, out EntryKind kind)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0 || t == "圆弧" || string.Equals(t, "Arc", StringComparison.OrdinalIgnoreCase))
            {
                kind = EntryKind.Arc;
                return true;
            }
            if (t == "线性" || string.Equals(t, "Linear", StringComparison.OrdinalIgnoreCase))
            {
                kind = EntryKind.Linear;
                return true;
            }
            if (t == "插削" || string.Equals(t, "Plunge", StringComparison.OrdinalIgnoreCase))
            {
                kind = EntryKind.Plunge;
                return true;
            }
            kind = EntryKind.None;
            return false;
        }

        /// <summary>v3 封闭进刀映射（空/缺失→Helix；契约 §5：与开放区域相同/螺旋/沿形状斜进刀/插削/无；未知返回 false）</summary>
        private static bool TryMapEngageClosed(string raw, out EngageKind kind)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0 || t == "螺旋" || string.Equals(t, "Helix", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.Helix;
                return true;
            }
            if (t == "与开放区域相同" || string.Equals(t, "SameAsOpen", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.SameAsOpen;
                return true;
            }
            if (t == "沿形状斜进刀" || t == "斜进刀" || string.Equals(t, "RampOnShape", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t, "Ramp", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.RampOnShape;
                return true;
            }
            if (t == "插削" || string.Equals(t, "Plunge", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.Plunge;
                return true;
            }
            if (t == "无" || string.Equals(t, "None", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.None;
                return true;
            }
            kind = EngageKind.None;
            return false;
        }

        /// <summary>v3 开放进刀映射（空/缺失→Arc；契约 §5：与封闭区域相同/线性/线性-相对于切削/圆弧/无；未知返回 false）</summary>
        private static bool TryMapEngageOpen(string raw, out EngageKind kind)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0 || t == "圆弧" || string.Equals(t, "Arc", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.Arc;
                return true;
            }
            if (t == "与封闭区域相同" || string.Equals(t, "SameAsClosed", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.SameAsClosed;
                return true;
            }
            if (t == "线性" || string.Equals(t, "Linear", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.Linear;
                return true;
            }
            if (t == "线性-相对于切削" || string.Equals(t, "LinearRelativeToCut", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t, "LinearRelative", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.LinearRelativeToCut;
                return true;
            }
            if (t == "无" || string.Equals(t, "None", StringComparison.OrdinalIgnoreCase))
            {
                kind = EngageKind.None;
                return true;
            }
            kind = EngageKind.None;
            return false;
        }

        /// <summary>v3 退刀类型映射（空/缺失→SameAsEngage；契约 §5：与进刀相同/线性/圆弧/抬刀；未知返回 false）</summary>
        private static bool TryMapRetractKind(string raw, out RetractKind kind)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0 || t == "与进刀相同" || string.Equals(t, "SameAsEngage", StringComparison.OrdinalIgnoreCase))
            {
                kind = RetractKind.SameAsEngage;
                return true;
            }
            if (t == "线性" || string.Equals(t, "Linear", StringComparison.OrdinalIgnoreCase))
            {
                kind = RetractKind.Linear;
                return true;
            }
            if (t == "圆弧" || string.Equals(t, "Arc", StringComparison.OrdinalIgnoreCase))
            {
                kind = RetractKind.Arc;
                return true;
            }
            if (t == "抬刀" || string.Equals(t, "Lift", StringComparison.OrdinalIgnoreCase))
            {
                kind = RetractKind.Lift;
                return true;
            }
            kind = RetractKind.SameAsEngage;
            return false;
        }

        /// <summary>v3 最终退刀类型映射（空/缺失→SameAsRetract；契约 §5：与退刀相同/抬刀；未知返回 false）</summary>
        private static bool TryMapFinalRetractKind(string raw, out FinalRetractKind kind)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0 || t == "与退刀相同" || string.Equals(t, "SameAsRetract", StringComparison.OrdinalIgnoreCase))
            {
                kind = FinalRetractKind.SameAsRetract;
                return true;
            }
            if (t == "抬刀" || string.Equals(t, "Lift", StringComparison.OrdinalIgnoreCase))
            {
                kind = FinalRetractKind.Lift;
                return true;
            }
            kind = FinalRetractKind.SameAsRetract;
            return false;
        }

        /// <summary>v3 进刀高度起点映射（空/缺失→PreviousLayer；契约 §5：当前层/前一层；未知返回 false）</summary>
        private static bool TryMapHeightFrom(string raw, out HeightFromKind kind)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0 || t == "前一层" || string.Equals(t, "Previous", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t, "PREVIOUS", StringComparison.OrdinalIgnoreCase))
            {
                kind = HeightFromKind.PreviousLayer;
                return true;
            }
            if (t == "当前层" || string.Equals(t, "Current", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t, "CURRENT", StringComparison.OrdinalIgnoreCase))
            {
                kind = HeightFromKind.CurrentLayer;
                return true;
            }
            kind = HeightFromKind.PreviousLayer;
            return false;
        }

        /// <summary>v3 单位映射（空/缺失→fallback；契约 §5：MM/mm/毫米、TOOL_PERCENT/刀具%/%/ToolPercent；未知返回 false）</summary>
        private static bool TryMapValueUnit(string raw, ValueUnit fallback, out ValueUnit unit)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0)
            {
                unit = fallback;
                return true;
            }
            if (string.Equals(t, "MM", StringComparison.OrdinalIgnoreCase) || t == "毫米")
            {
                unit = ValueUnit.Millimeter;
                return true;
            }
            if (string.Equals(t, "TOOL_PERCENT", StringComparison.OrdinalIgnoreCase) || t == "刀具%" || t == "%"
                || string.Equals(t, "ToolPercent", StringComparison.OrdinalIgnoreCase))
            {
                unit = ValueUnit.ToolPercent;
                return true;
            }
            unit = fallback;
            return false;
        }

        private static string UnitText(ValueUnit unit)
        {
            return unit == ValueUnit.ToolPercent ? "TOOL_PERCENT(刀具%)" : "MM";
        }

        private static string FeedText(double? feed)
        {
            return feed.HasValue ? F(feed.Value) : "null";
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

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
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

        /// <summary>规划失败/写失败/异常时清空刀轨（Init + End，不写任何点）</summary>
        private static void WriteEmptyPath(UFSession ufs, IntPtr pathPtr, string logPath, int planVersion)
        {
            string tag = VerTag(planVersion);
            try
            {
                ufs.Path.InitToolPath(pathPtr);
                ufs.Path.EndToolPath(pathPtr);
                LogBoth(logPath, tag + " 已输出空刀轨（未写任何运动）。");
            }
            catch (Exception ex)
            {
                LogBoth(logPath, tag + "[失败] 清空刀轨失败: " + Describe(ex));
            }
        }

        /// <summary>
        /// 把引擎 Motion 序列写成 UF Path：
        ///   · 首点：result.Motions[0].Start 用 Linear（MotionType 同首条 Motion、feed 0/None）写成起刀点（沿用「首点 + 每段终点」结构）；
        ///   · Rapid/Link → CreateLinearMotion（MotionTypeRapid、feed 0/None；Retract 走 MotionTypeRetract）；
        ///   · Linear → CreateLinearMotion（按 Role 映射 MotionType，写终点；Motion.Feed 有值→PerMinute，否则 0/None）；
        ///   · Arc → CreateCircularMotion；Helix → CreateHelicalMotion（整段 start→end，MotionType 按 Role，feed 同上）；
        ///   · Role → UF MotionType（决定 NX 显示颜色）：Cut→Cut（蓝），Entry/Plunge→Engage（黄），
        ///     Retract/Exit→Retract（粉），Link→Rapid（快移）；
        ///   · 未知 Type / 缺失或非法 ArcSpec → 抛明确异常 → 外层写错误日志并输出空刀轨，禁止静默降级为直线。
        /// </summary>
        private static bool WriteMotions(UFSession ufs, IntPtr pathPtr, PlanResult result, string logPath, int planVersion)
        {
            string tag = VerTag(planVersion);
            int count = result.Motions == null ? 0 : result.Motions.Count;
            int index = -1;
            string desc = "";
            bool initialized = false;
            try
            {
                if (result.Motions == null)
                    throw new InvalidOperationException("PlanResult.Motions 为 null，无法写入 UF Path。");

                // 先整体校验：非法数据在 InitToolPath 之前就失败，不产生半截刀轨；由上层 WriteEmptyPath 输出空刀轨。
                for (int i = 0; i < count; i++) ValidateWritableMotion(result.Motions[i], i);

                ufs.Path.InitToolPath(pathPtr);
                initialized = true;

                if (count > 0)
                {
                    // 起刀点：写入第一条 Motion 的 Start（MotionType 跟首条 Motion 走，feed 0/None）。
                    Motion first = result.Motions[0];
                    WriteLinear(ufs, pathPtr, first.Start, first.ToolAxis, MapUfMotionType(first), null);
                }

                int rapidCount = 0, linearCount = 0, arcCount = 0, helixCount = 0, engageCount = 0, retractCount = 0;
                for (int i = 0; i < count; i++)
                {
                    Motion m = result.Motions[i];
                    index = i;
                    desc = MotionDesc(m);
                    if (m.Role == MotionRole.Entry || m.Role == MotionRole.Plunge) engageCount++;
                    else if (m.Role == MotionRole.Retract || m.Role == MotionRole.Exit) retractCount++;
                    try
                    {
                        switch (m.Type)
                        {
                            case MotionType.Rapid:
                                rapidCount++;
                                WriteLinear(ufs, pathPtr, m.End, m.ToolAxis, MapUfMotionType(m), null);
                                break;
                            case MotionType.Linear:
                                linearCount++;
                                WriteLinear(ufs, pathPtr, m.End, m.ToolAxis, MapUfMotionType(m), m.Feed);
                                break;
                            case MotionType.Arc:
                                arcCount++;
                                WriteCircularMotion(ufs, pathPtr, m, false);
                                break;
                            case MotionType.Helix:
                                helixCount++;
                                WriteCircularMotion(ufs, pathPtr, m, true);
                                break;
                            default:
                                throw new InvalidOperationException("MotionType=" + m.Type + "（值 "
                                    + ((int)m.Type).ToString(CultureInfo.InvariantCulture) + "）未知，无法写入 UF Path；禁止降级为直线。");
                        }
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("写 Motion 序号 " + i.ToString(CultureInfo.InvariantCulture)
                            + " 失败（" + desc + "）：" + Describe(ex));
                    }
                }

                ufs.Path.EndToolPath(pathPtr);
                initialized = false;

                if (planVersion == 1)
                {
                    LogBoth(logPath, tag + " UF Path 写入：" + count.ToString(CultureInfo.InvariantCulture)
                        + " 条 Motion（首点 + 每段终点；全部 MotionTypeCut，进给沿用工序）。");
                }
                else
                {
                    LogBoth(logPath, tag + " UF Path 写入：" + count.ToString(CultureInfo.InvariantCulture)
                        + " 条 Motion（首点 1 个起刀点 Linear（类型同首条 Motion）/0/None；Rapid " + rapidCount.ToString(CultureInfo.InvariantCulture)
                        + "，Linear " + linearCount.ToString(CultureInfo.InvariantCulture)
                        + "，Arc " + arcCount.ToString(CultureInfo.InvariantCulture)
                        + "，Helix " + helixCount.ToString(CultureInfo.InvariantCulture)
                        + "；Role→MotionType：Cut→Cut，Entry/Plunge→Engage（" + engageCount.ToString(CultureInfo.InvariantCulture)
                        + "），Retract/Exit→Retract（" + retractCount.ToString(CultureInfo.InvariantCulture)
                        + "），Link→Rapid；Rapid/Retract 无进给 0/None，其余 feed 有值→FeedUnitPerMinute/null→0/None）。");
                }
                return true;
            }
            catch (Exception ex)
            {
                LogBoth(logPath, tag + "[失败] 写 UF Path 失败"
                    + (index >= 0 ? "（Motion 序号 " + index.ToString(CultureInfo.InvariantCulture) + "，" + desc + "）" : "")
                    + ": " + Describe(ex));
                if (initialized)
                {
                    // 已 InitToolPath：先 End 关闭半截刀轨；返回 false 后由上层 WriteEmptyPath 再 Init+End 输出空刀轨
                    // （沿用 v1 失败处理模式；重复 Init/End 是否安全需 NX 实机确认）。
                    try { ufs.Path.EndToolPath(pathPtr); } catch { }
                }
                return false;
            }
        }

        private static void ValidateWritableMotion(Motion m, int index)
        {
            if (m == null)
                throw new InvalidOperationException("Motion 序号 " + index.ToString(CultureInfo.InvariantCulture) + " 为 null。");
            string prefix = "Motion 序号 " + index.ToString(CultureInfo.InvariantCulture) + "（Type=" + m.Type + "，Role=" + m.Role + "）";
            if (!m.Start.IsFinite)
                throw new InvalidOperationException(prefix + " 的 Start 坐标非有限值。");
            if (!m.End.IsFinite)
                throw new InvalidOperationException(prefix + " 的 End 坐标非有限值。");
            if (!IsFinite(m.ToolAxis.X) || !IsFinite(m.ToolAxis.Y) || !IsFinite(m.ToolAxis.Z)
                || (m.ToolAxis.X == 0.0 && m.ToolAxis.Y == 0.0 && m.ToolAxis.Z == 0.0))
                throw new InvalidOperationException(prefix + " 的 ToolAxis 非有限或为零向量。");
            if (m.Feed.HasValue && !IsFinite(m.Feed.Value))
                throw new InvalidOperationException(prefix + " 的 Feed 非有限值。");

            switch (m.Type)
            {
                case MotionType.Rapid:
                case MotionType.Linear:
                    return;
                case MotionType.Arc:
                case MotionType.Helix:
                    ValidateArcSpec(m.Arc, prefix);
                    return;
                default:
                    throw new InvalidOperationException(prefix + " 的 MotionType 未知（值 "
                        + ((int)m.Type).ToString(CultureInfo.InvariantCulture) + "）；拒绝按直线写入。");
            }
        }

        private static void ValidateArcSpec(ArcSpec arc, string prefix)
        {
            if (arc == null)
                throw new InvalidOperationException(prefix + " 缺少 ArcSpec（arc 为空），拒绝按直线写入。");
            if (!arc.Center.IsFinite)
                throw new InvalidOperationException(prefix + " 的 Arc.Center 坐标非有限值。");
            if (!IsFinite(arc.Radius) || arc.Radius <= 0.0)
                throw new InvalidOperationException(prefix + " 的 Arc.Radius=" + F(arc.Radius) + " 非法（必须为大于 0 的有限值）。");
            if (!IsFinite(arc.Tolerance) || arc.Tolerance < 0.0)
                throw new InvalidOperationException(prefix + " 的 Arc.Tolerance=" + F(arc.Tolerance) + " 非法（必须为非负有限值）。");
            if (!IsFinite(arc.SweepDeg) || Math.Abs(arc.SweepDeg) <= 0.0)
                throw new InvalidOperationException(prefix + " 的 Arc.SweepDeg=" + F(arc.SweepDeg) + " 非法（必须为非零有限值）。");
        }

        private static string MotionDesc(Motion m)
        {
            string ctx = "";
            if (m.Context != null)
            {
                ctx = "，Seq=" + m.Context.Sequence.ToString(CultureInfo.InvariantCulture)
                    + "，Layer=" + m.Context.LayerIndex.ToString(CultureInfo.InvariantCulture)
                    + "，Path=" + m.Context.PathIndex.ToString(CultureInfo.InvariantCulture);
            }
            return "Type=" + m.Type + "，Role=" + m.Role + ctx;
        }

        private static void ResolveFeed(double? feed, out double feedValue, out UFPath.FeedUnit feedUnit)
        {
            if (feed.HasValue)
            {
                feedValue = feed.Value;
                feedUnit = UFPath.FeedUnit.FeedUnitPerMinute;
            }
            else
            {
                feedValue = 0.0;
                feedUnit = UFPath.FeedUnit.FeedUnitNone;
            }
        }

        /// <summary>
        /// 引擎 Motion.Role → UF Path MotionType（决定 NX 刀轨显示颜色，参照 NX 文档 PathDisplayColors/MotionType）：
        ///   Cut → MotionTypeCut（蓝）；Entry/Plunge → MotionTypeEngage（黄）；
        ///   Retract/Exit → MotionTypeRetract（粉）；Link → MotionTypeRapid（快移，红）。
        /// </summary>
        private static UFPath.MotionType MapUfMotionType(Motion m)
        {
            switch (m.Role)
            {
                case MotionRole.Cut:
                    return UFPath.MotionType.MotionTypeCut;
                case MotionRole.Entry:
                case MotionRole.Plunge:
                    return UFPath.MotionType.MotionTypeEngage;
                case MotionRole.Retract:
                case MotionRole.Exit:
                    return UFPath.MotionType.MotionTypeRetract;
            }
            return m.Type == MotionType.Rapid
                ? UFPath.MotionType.MotionTypeRapid
                : UFPath.MotionType.MotionTypeCut;
        }

        private static void WriteLinear(UFSession ufs, IntPtr pathPtr, Point3 p, Vec3 axis,
            UFPath.MotionType type, double? feed)
        {
            UFPath.LinearMotion m = new UFPath.LinearMotion();
            m.position = new double[] { p.X, p.Y, p.Z };
            m.tool_axis = new double[] { axis.X, axis.Y, axis.Z };
            m.type = type;
            if (type == UFPath.MotionType.MotionTypeRapid)
            {
                m.feed_value = 0.0;
                m.feed_unit = UFPath.FeedUnit.FeedUnitNone;
            }
            else
            {
                double feedValue;
                UFPath.FeedUnit feedUnit;
                ResolveFeed(feed, out feedValue, out feedUnit);
                m.feed_value = feedValue;
                m.feed_unit = feedUnit;
            }
            ufs.Path.CreateLinearMotion(pathPtr, ref m);
        }

        private static void WriteCircularMotion(UFSession ufs, IntPtr pathPtr, Motion motion, bool helical)
        {
            ArcSpec arc = motion.Arc;
            double feedValue;
            UFPath.FeedUnit feedUnit;
            ResolveFeed(motion.Feed, out feedValue, out feedUnit);

            double[] start = new double[] { motion.Start.X, motion.Start.Y, motion.Start.Z };
            double[] end = new double[] { motion.End.X, motion.End.Y, motion.End.Z };
            double[] startToolAxis = new double[] { motion.ToolAxis.X, motion.ToolAxis.Y, motion.ToolAxis.Z };
            double[] endToolAxis = new double[] { motion.ToolAxis.X, motion.ToolAxis.Y, motion.ToolAxis.Z };
            double[] arcAxis = new double[] { 0.0, 0.0, 1.0 };
            double[] center = new double[] { arc.Center.X, arc.Center.Y, arc.Center.Z };

            if (!helical)
            {
                UFPath.CircularMotion cm = new UFPath.CircularMotion();
                cm.start = start;
                cm.start_tool_axis = startToolAxis;
                cm.end = end;
                cm.end_tool_axis = endToolAxis;
                cm.arc_axis = arcAxis;
                cm.arc_center = center;
                cm.arc_radius = arc.Radius;
                cm.tolerance = arc.Tolerance;
                cm.feed_value = feedValue;
                cm.feed_unit = feedUnit;
                cm.type = MapUfMotionType(motion);
                cm.material_side = UFPath.Side.SideLeft;   // 参考文章写法
                cm.shape = arc.Clockwise ? UFPath.Shape.ShapeCircularCw : UFPath.Shape.ShapeCircularCcw;
                ufs.Path.CreateCircularMotion(pathPtr, ref cm);
            }
            else
            {
                UFPath.HelicalMotion hm = new UFPath.HelicalMotion();
                hm.start = start;
                hm.start_tool_axis = startToolAxis;
                hm.end = end;
                hm.end_tool_axis = endToolAxis;
                hm.arc_axis = arcAxis;
                hm.arc_center = center;
                hm.arc_radius = arc.Radius;
                hm.tolerance = arc.Tolerance;
                hm.times = Math.Abs(arc.SweepDeg) / 360.0;
                hm.feed_value = feedValue;
                hm.feed_unit = feedUnit;
                hm.type = MapUfMotionType(motion);
                hm.material_side = UFPath.Side.SideLeft;   // 参考文章写法
                hm.shape = arc.Clockwise ? UFPath.Shape.ShapeHelicalCw : UFPath.Shape.ShapeHelicalCcw;
                ufs.Path.CreateHelicalMotion(pathPtr, ref hm);
            }
        }

        private static void LogDiagnostic(string logPath, PlanDiagnostic d, int planVersion)
        {
            string tag = VerTag(planVersion);
            string level = d.Severity == DiagnosticSeverity.Error ? "错误"
                : (d.Severity == DiagnosticSeverity.Warning ? "警告" : "信息");
            string ctx = "";
            if (d.LayerIndex.HasValue) ctx += " 层#" + d.LayerIndex.Value.ToString(CultureInfo.InvariantCulture);
            if (d.PathIndex.HasValue) ctx += " 路径#" + d.PathIndex.Value.ToString(CultureInfo.InvariantCulture);
            LogBoth(logPath, tag + "[" + level + "] " + d.Code + ": " + d.Message + ctx);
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
