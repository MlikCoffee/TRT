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

    /// <summary>规划请求（协议版本 1 = v1 兼容行为；2 = v1.5 安全移动/进退刀）。</summary>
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
