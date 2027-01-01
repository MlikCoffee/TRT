using System;
using System.Collections.Generic;

namespace TrtEngine
{
    public enum ProcessKind
    {
        Mill,
        Additive,
        Welding
    }

    public enum PatternKind
    {
        CurveTrace,
        ZigZag,
        Raster,
        Spiral,
        Point
    }

    public enum StepoverMode
    {
        Constant,
        ToolPercent
    }

    public enum EntryKind
    {
        None,
        Helix,
        Ramp,
        Plunge,
        Arc,
        Linear
    }

    /// <summary>v3 NX 风格进刀类型（封闭/开放各自只允许对应子集）。</summary>
    public enum EngageKind
    {
        SameAsOpen,          // 与开放区域相同（Closed 用）
        SameAsClosed,        // 与封闭区域相同（Open 用）
        None,                // 无
        Helix,               // 螺旋（封闭）
        RampOnShape,         // 沿形状斜进刀（封闭）
        Plunge,              // 插削（封闭）
        Linear,              // 线性（开放）
        LinearRelativeToCut, // 线性-相对于切削（开放；v1 几何暂时与 Linear 相同）
        Arc                  // 圆弧（开放）
    }

    /// <summary>v3 退刀类型（NX：与进刀相同 / 线性 / 圆弧 / 抬刀）。</summary>
    public enum RetractKind
    {
        SameAsEngage,
        Linear,
        Arc,
        Lift
    }

    /// <summary>v3 最终退刀类型（与退刀相同 / 抬刀）。</summary>
    public enum FinalRetractKind
    {
        SameAsRetract,
        Lift
    }

    /// <summary>v3 进刀高度起点。</summary>
    public enum HeightFromKind
    {
        CurrentLayer,
        PreviousLayer
    }

    /// <summary>v3 尺寸单位：mm 或 刀具直径百分比（%刀具）。</summary>
    public enum ValueUnit
    {
        Millimeter,
        ToolPercent
    }

    public enum LayerMode
    {
        Absolute,
        Incremental
    }

    public enum ToolKind
    {
        EndMill,
        BallMill,
        BullNose,
        Drill,
        Tap,
        TShape,
        Other
    }

    public enum MotionType
    {
        Rapid,
        Linear,
        Arc,
        Helix
    }

    public enum MotionRole
    {
        Cut,
        Link,
        Entry,
        Exit,
        Plunge,
        Retract
    }

    public enum DiagnosticSeverity
    {
        Info,
        Warning,
        Error
    }

    /// <summary>规划请求（协议版本 1 = v1 兼容；2 = v1.5 安全移动/进退刀；3 = NX 风格进退刀）。</summary>
    public sealed class PlanRequest
    {
        public int SchemaVersion { get; set; } = 1;

        public ProcessKind Process { get; set; } = ProcessKind.Mill;
        public ToolSpec Tool { get; set; } = new ToolSpec();
        public IReadOnlyList<TrajectoryCurve> Curves { get; set; } = Array.Empty<TrajectoryCurve>();
        public LayerSpec Layers { get; set; } = new LayerSpec();
        public MachiningParams Params { get; set; } = new MachiningParams();
        public PlanOptions Options { get; set; } = new PlanOptions();
    }

    public sealed class ToolSpec
    {
        public ToolKind Kind { get; set; } = ToolKind.EndMill;
        public double Diameter { get; set; }
        public double CornerRadius { get; set; }
        public double Length { get; set; }
        public string Name { get; set; }
    }

    /// <summary>一条轨迹点列（v1：点列为刀位/跟踪点路径，MCS XY，mm）。</summary>
    public sealed class TrajectoryCurve
    {
        public string Id { get; set; } = "";
        public IReadOnlyList<Point2> Points { get; set; } = Array.Empty<Point2>();
        public bool Reverse { get; set; }
        public bool Closed { get; set; }
    }

    public sealed class LayerSpec
    {
        public LayerMode Mode { get; set; } = LayerMode.Absolute;
        public IReadOnlyList<double> ZValues { get; set; } = new[] { 0.0 };
        public double Z0 { get; set; }
        public double ZStep { get; set; } = 1.0;
        public int ZCount { get; set; } = 1;
    }

    public sealed class MachiningParams
    {
        public PatternKind Pattern { get; set; } = PatternKind.CurveTrace;
        public StepoverMode StepoverMode { get; set; } = StepoverMode.Constant;
        public double Stepover { get; set; }

        public EntryKind ClosedEntry { get; set; } = EntryKind.Helix;
        public EntryKind OpenEntry { get; set; } = EntryKind.Arc;

        public double? CutFeed { get; set; }
        public double? PlungeFeed { get; set; }
        public double? LeadFeed { get; set; }

        /// <summary>安全高度：最高切削层 Z + SafeClearance（v1.5 使用，必须 &gt; 0）。</summary>
        public double SafeClearance { get; set; } = 10.0;

        /// <summary>封闭曲线螺旋进刀半径（mm，v1.5）。</summary>
        public double HelixRadius { get; set; } = 5.0;

        /// <summary>封闭曲线螺旋进刀每圈 Z 下降量（mm/圈，正数，v1.5）。</summary>
        public double HelixPitch { get; set; } = 5.0;

        /// <summary>封闭曲线斜进刀角度（度，0 &lt; angle &lt; 90，v1.5）。</summary>
        public double RampAngleDeg { get; set; } = 30.0;

        /// <summary>开放曲线圆弧进刀半径（mm，v1.5）。</summary>
        public double ArcRadius { get; set; } = 5.0;

        /// <summary>开放曲线线性进刀长度（mm，v1.5）。</summary>
        public double LeadInLength { get; set; } = 5.0;

        /// <summary>v3（SchemaVersion=3）NX 风格进刀参数；v1/v2 不使用。</summary>
        public EngageSpec Engage { get; set; } = new EngageSpec();

        /// <summary>v3（SchemaVersion=3）NX 风格退刀参数；v1/v2 不使用。</summary>
        public RetractSpec Retract { get; set; } = new RetractSpec();

        /// <summary>
        /// 径向分层（附加刀路）：在基准轨迹旁等距复制平行轨迹。
        /// 只对 CurveTrace 生效；PassCount=0 表示不启用（默认，行为与之前完全一致）。
        /// </summary>
        public RadialSpec Radial { get; set; } = new RadialSpec();
    }

    /// <summary>
    /// 径向分层（附加刀路）参数。
    /// 基准道次 = 原轨迹；第 i 条附加道次 = 原轨迹沿 <see cref="ToLeft"/> 方向偏置 i × <see cref="Step"/>。
    /// </summary>
    public sealed class RadialSpec
    {
        /// <summary>附加刀路数（0 = 不启用）。</summary>
        public int PassCount { get; set; }

        /// <summary>径向步距（mm，必须 &gt; 0）。</summary>
        public double Step { get; set; }

        /// <summary>偏置方向：true = 沿前进方向左侧；false = 右侧。</summary>
        public bool ToLeft { get; set; } = true;
    }

    /// <summary>v3 NX 风格进刀参数（默认值参考 NX 型腔铣截图）。</summary>
    public sealed class EngageSpec
    {
        public EngageKind Closed { get; set; } = EngageKind.Helix;
        public EngageKind Open { get; set; } = EngageKind.Arc;
        public double HelixDiameter { get; set; } = 90.0;   // 默认 90% 刀具
        public ValueUnit HelixDiameterUnit { get; set; } = ValueUnit.ToolPercent;
        public double RampAngleDeg { get; set; } = 15.0;
        public double Height { get; set; } = 3.0;            // mm，切削层上方开始进刀
        public HeightFromKind HeightFrom { get; set; } = HeightFromKind.PreviousLayer;
        public double ArcRadius { get; set; } = 50.0;        // 默认 50% 刀具
        public ValueUnit ArcRadiusUnit { get; set; } = ValueUnit.ToolPercent;
        public double ArcAngleDeg { get; set; } = 90.0;
        public double LeadLength { get; set; } = 5.0;        // 开放线性长度
        public ValueUnit LeadLengthUnit { get; set; } = ValueUnit.Millimeter;
    }

    /// <summary>v3 NX 风格退刀参数。</summary>
    public sealed class RetractSpec
    {
        public RetractKind Type { get; set; } = RetractKind.SameAsEngage;
        public FinalRetractKind FinalType { get; set; } = FinalRetractKind.SameAsRetract;
        public double Length { get; set; } = 5.0;
        public ValueUnit LengthUnit { get; set; } = ValueUnit.Millimeter;
        public double ArcRadius { get; set; } = 50.0;
        public ValueUnit ArcRadiusUnit { get; set; } = ValueUnit.ToolPercent;
        public double ArcAngleDeg { get; set; } = 90.0;
    }

    public sealed class PlanOptions
    {
        public double DuplicateToleranceMm { get; set; } = 0.0001;
        public int MaxMotions { get; set; } = 2_000_000;
        public bool AllowDirectLinkAcrossLayers { get; set; } = true;
    }

    /// <summary>一条运动。Start/End 明确写出；v1 仅使用 Linear。</summary>
    public sealed class Motion
    {
        public MotionType Type { get; set; }
        public MotionRole Role { get; set; }
        public Point3 Start { get; set; }
        public Point3 End { get; set; }
        public Vec3 ToolAxis { get; set; } = Vec3.UnitZ;
        public double? Feed { get; set; }
        public ArcSpec Arc { get; set; }
        public MotionContext Context { get; set; } = new MotionContext();
    }

    public sealed class ArcSpec
    {
        public Point3 Center { get; set; }
        public double Radius { get; set; }
        public bool Clockwise { get; set; }
        public double SweepDeg { get; set; }
        public double Pitch { get; set; }
        /// <summary>圆弧/螺旋输出给宿主的弦高容差（mm）。</summary>
        public double Tolerance { get; set; } = 0.01;
    }

    public sealed class MotionContext
    {
        public int Sequence { get; set; }
        public int LayerIndex { get; set; } = -1;
        public int PathIndex { get; set; } = -1;
        public string CurveId { get; set; }
    }

    public sealed class PlanResult
    {
        public bool Success { get; set; }
        public IReadOnlyList<Motion> Motions { get; set; } = Array.Empty<Motion>();
        public PlanMetrics Metrics { get; set; } = new PlanMetrics();
        public IReadOnlyList<PlanDiagnostic> Diagnostics { get; set; } = Array.Empty<PlanDiagnostic>();
    }

    public sealed class PlanMetrics
    {
        public double CutLength { get; set; }
        public double LinkLength { get; set; }
        public double RapidLength { get; set; }
        public double TotalLength { get; set; }
        public int LayerCount { get; set; }
        public int CurveCount { get; set; }
        /// <summary>径向分层的附加刀路数（0 = 未启用）。</summary>
        public int RadialPassCount { get; set; }
        public int CutMoveCount { get; set; }
        public int LinkMoveCount { get; set; }
        public int RapidMoveCount { get; set; }
        public int MotionCount { get; set; }
        public double MinX { get; set; }
        public double MinY { get; set; }
        public double MinZ { get; set; }
        public double MaxX { get; set; }
        public double MaxY { get; set; }
        public double MaxZ { get; set; }
    }

    public sealed class PlanDiagnostic
    {
        public DiagnosticSeverity Severity { get; set; }
        public string Code { get; set; } = "";
        public string Message { get; set; } = "";
        public int? LayerIndex { get; set; }
        public int? PathIndex { get; set; }
        public string Source { get; set; }
    }
}
