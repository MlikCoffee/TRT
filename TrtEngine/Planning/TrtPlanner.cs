using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace TrtEngine
{
    /// <summary>
    /// TrtEngine v1 规划器：仅实现 Pattern=CurveTrace（沿曲线/中心线）。
    /// 选中点列直接作为刀位/跟踪点路径；不做刀径偏置、切触点、刀补、面法向。
    /// 注意：v1 的段间/层间连接是直接进给直线，不抬刀、无进退刀，只用于验证，不能上机。
    /// </summary>
    public sealed class TrtPlanner : IPlanner
    {
        private const int MaxLayers = 10000;
        private const double ContinuityTolerance = 1e-6;

        private sealed class ValidatedCurve
        {
            public string Id;
            public List<Point2> Points;
            public bool Closed;
        }

        public PlanResult Plan(PlanRequest request, CancellationToken cancellationToken = default)
        {
            var diagnostics = new List<PlanDiagnostic>();
            try
            {
                return PlanCore(request, diagnostics, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                AddError(diagnostics, "TRT-E-CANCEL-001", "规划已取消。");
                return Fail(diagnostics);
            }
            catch (Exception ex)
            {
                AddError(diagnostics, "TRT-E-INTERNAL-001", "内部错误：" + ex.Message);
                return Fail(diagnostics);
            }
        }

        private PlanResult PlanCore(PlanRequest request, List<PlanDiagnostic> diagnostics, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            if (request == null)
            {
                AddError(diagnostics, "TRT-E-INPUT-001", "请求不能为空。");
                return Fail(diagnostics);
            }

            if (request.SchemaVersion != 1 && request.SchemaVersion != 2)
            {
                AddError(diagnostics, "TRT-E-INPUT-002",
                    string.Format(CultureInfo.InvariantCulture, "SchemaVersion 必须为 1 或 2，实际为 {0}。", request.SchemaVersion));
            }

            if (request.Tool == null)
            {
                AddError(diagnostics, "TRT-E-INPUT-003", "Tool 不能为空。");
            }
            else
            {
                ValidateTool(request.Tool, diagnostics);
            }

            if (request.Curves == null || request.Curves.Count == 0)
            {
                AddError(diagnostics, "TRT-E-INPUT-004", "至少需要一条轨迹曲线。");
            }

            if (request.Layers == null)
            {
                AddError(diagnostics, "TRT-E-INPUT-005", "Layers 不能为空。");
            }

            if (request.Params == null)
            {
                AddError(diagnostics, "TRT-E-INPUT-006", "Params 不能为空。");
            }
            else
            {
                ValidatePattern(request.Params, request.SchemaVersion, diagnostics);
            }

            var options = request.Options ?? new PlanOptions();
            if (!GeometryMath.IsFinite(options.DuplicateToleranceMm) || options.DuplicateToleranceMm < 0.0)
            {
                AddError(diagnostics, "TRT-E-OPTIONS-001", "DuplicateToleranceMm 必须为非负有限值。");
            }
            if (options.MaxMotions <= 0)
            {
                AddError(diagnostics, "TRT-E-OPTIONS-002", "MaxMotions 必须为正数。");
            }

            if (!Enum.IsDefined(typeof(ProcessKind), request.Process))
            {
                AddError(diagnostics, "TRT-E-INPUT-007", "Process 不是有效的加工类型。");
            }

            if (HasErrors(diagnostics))
            {
                return Fail(diagnostics);
            }

            List<double> layers = ResolveLayers(request.Layers, diagnostics);
            if (layers == null || HasErrors(diagnostics))
            {
                return Fail(diagnostics);
            }

            // 焊接：只允许单层（引擎防御；适配层也应保证只传一层）。
            if (request.Process == ProcessKind.Welding && layers.Count > 1)
            {
                AddError(diagnostics, "TRT-E-WELD-001",
                    string.Format(CultureInfo.InvariantCulture, "焊接只支持单层，实际解析出 {0} 层。", layers.Count));
                return Fail(diagnostics);
            }

            // v1 没有安全连接策略；跨层直接连接必须显式允许（v1.5 SchemaVersion=2 走安全策略）。
            if (request.SchemaVersion == 1 && layers.Count > 1 && !options.AllowDirectLinkAcrossLayers)
            {
                AddError(diagnostics, "TRT-E-LINK-001",
                    "存在跨层连接，但 AllowDirectLinkAcrossLayers=false；v1 没有安全连接策略。");
                return Fail(diagnostics);
            }

            List<ValidatedCurve> curves = NormalizeCurves(request.Curves, options, diagnostics);
            if (HasErrors(diagnostics))
            {
                return Fail(diagnostics);
            }
            if (curves.Count == 0)
            {
                AddError(diagnostics, "TRT-E-GEOM-002", "没有有效轨迹曲线。");
                return Fail(diagnostics);
            }

            if (request.SchemaVersion == 2)
            {
                return PlanSafe(request, layers, curves, diagnostics, ct);
            }

            ct.ThrowIfCancellationRequested();

            long pathCount = (long)layers.Count * curves.Count;
            long cutMoveCount = 0;
            for (int i = 0; i < curves.Count; i++)
            {
                cutMoveCount += (long)(curves[i].Points.Count - 1) * layers.Count;
            }
            long linkMoveCount = Math.Max(0L, pathCount - 1L);
            long totalMoves = cutMoveCount + linkMoveCount;
            if (totalMoves > options.MaxMotions)
            {
                AddError(diagnostics, "TRT-E-LIMIT-001",
                    string.Format(CultureInfo.InvariantCulture,
                        "运动数 {0} 超过 MaxMotions={1}。", totalMoves, options.MaxMotions));
                return Fail(diagnostics);
            }

            var motions = new List<Motion>((int)totalMoves);
            double cutLength = 0.0;
            double linkLength = 0.0;
            Point3? current = null;
            int sequence = 0;
            int pathIndex = 0;

            for (int layerIndex = 0; layerIndex < layers.Count; layerIndex++)
            {
                ct.ThrowIfCancellationRequested();
                double z = layers[layerIndex];

                for (int curveIndex = 0; curveIndex < curves.Count; curveIndex++)
                {
                    ValidatedCurve curve = curves[curveIndex];
                    var first = new Point3(curve.Points[0].X, curve.Points[0].Y, z);

                    if (current.HasValue)
                    {
                        double linkDistance = GeometryMath.Distance3(current.Value, first);
                        motions.Add(new Motion
                        {
                            Type = MotionType.Linear,
                            Role = MotionRole.Link,
                            Start = current.Value,
                            End = first,
                            ToolAxis = Vec3.UnitZ,
                            Feed = null,
                            Context = new MotionContext
                            {
                                Sequence = sequence++,
                                LayerIndex = layerIndex,
                                PathIndex = -1,
                                CurveId = null
                            }
                        });
                        linkLength += linkDistance;
                    }

                    for (int pointIndex = 0; pointIndex < curve.Points.Count - 1; pointIndex++)
                    {
                        var start = new Point3(curve.Points[pointIndex].X, curve.Points[pointIndex].Y, z);
                        var end = new Point3(curve.Points[pointIndex + 1].X, curve.Points[pointIndex + 1].Y, z);
                        motions.Add(new Motion
                        {
                            Type = MotionType.Linear,
                            Role = MotionRole.Cut,
                            Start = start,
                            End = end,
                            ToolAxis = Vec3.UnitZ,
                            Feed = null,
                            Context = new MotionContext
                            {
                                Sequence = sequence++,
                                LayerIndex = layerIndex,
                                PathIndex = pathIndex,
                                CurveId = curve.Id
                            }
                        });
                        cutLength += GeometryMath.Distance3(start, end);
                        current = end;
                    }

                    pathIndex++;
                }
            }

            if (motions.Count != (int)totalMoves)
            {
                AddError(diagnostics, "TRT-E-VERIFY-001",
                    string.Format(CultureInfo.InvariantCulture,
                        "运动数不一致：生成 {0}，预期 {1}。", motions.Count, totalMoves));
                return Fail(diagnostics);
            }

            if (!VerifyMotions(motions, layers, diagnostics))
            {
                return Fail(diagnostics);
            }

            var metrics = BuildMetrics(motions, layers.Count, curves.Count);
            metrics.CutLength = cutLength;
            metrics.LinkLength = linkLength;
            metrics.RapidLength = 0.0;
            metrics.TotalLength = cutLength + linkLength;
            metrics.LayerCount = layers.Count;
            metrics.CurveCount = curves.Count;
            metrics.CutMoveCount = (int)cutMoveCount;
            metrics.LinkMoveCount = (int)linkMoveCount;
            metrics.MotionCount = motions.Count;

            // v1 的段间/层间连接是直接进给直线；必须明确提示不能上机。
            AddWarning(diagnostics, "TRT-W-SAFETY-001",
                "v1 的段间/层间连接为直接进给直线（不抬刀、无安全高度、无进退刀），仅用于行为对齐/验证，不能直接上机。");

            return new PlanResult
            {
                Success = true,
                Motions = motions.ToArray(),
                Metrics = metrics,
                Diagnostics = diagnostics.ToArray()
            };
        }

        private static void ValidateTool(ToolSpec tool, List<PlanDiagnostic> diagnostics)
        {
            if (!GeometryMath.IsFinite(tool.Diameter) || tool.Diameter < 0.0
                || !GeometryMath.IsFinite(tool.CornerRadius) || tool.CornerRadius < 0.0
                || !GeometryMath.IsFinite(tool.Length) || tool.Length < 0.0)
            {
                AddError(diagnostics, "TRT-E-TOOL-001", "刀具几何包含非有限值或负值。");
            }
        }

        private static void ValidatePattern(MachiningParams parameters, int schemaVersion, List<PlanDiagnostic> diagnostics)
        {
            if (!Enum.IsDefined(typeof(PatternKind), parameters.Pattern))
            {
                AddError(diagnostics, "TRT-E-PATTERN-001", "Pattern 不是有效的轨迹模式。");
                return;
            }

            if (parameters.Pattern != PatternKind.CurveTrace)
            {
                AddError(diagnostics, "TRT-E-PATTERN-001",
                    string.Format(CultureInfo.InvariantCulture,
                        "v1 只支持 Pattern=CurveTrace，暂不支持 {0}。", parameters.Pattern));
            }

            // v1 只做几何；进退刀/步距等参数接收但不生效，给 Info 说明。v1.5 起进退刀生效。
            if (schemaVersion == 1
                && (parameters.ClosedEntry != EntryKind.None || parameters.OpenEntry != EntryKind.None))
            {
                AddInfo(diagnostics, "TRT-I-ENTRY-001",
                    "v1 CurveTrace 不使用进退刀参数（ClosedEntry/OpenEntry 暂未生效）。");
            }
        }

        private static List<double> ResolveLayers(LayerSpec spec, List<PlanDiagnostic> diagnostics)
        {
            var result = new List<double>();
            if (spec == null)
            {
                AddError(diagnostics, "TRT-E-LAYER-000", "Layers 不能为空。");
                return null;
            }

            if (spec.Mode == LayerMode.Absolute)
            {
                if (spec.ZValues == null || spec.ZValues.Count == 0)
                {
                    AddError(diagnostics, "TRT-E-LAYER-001", "绝对 Z 列表不能为空。");
                    return null;
                }
                if (spec.ZValues.Count > MaxLayers)
                {
                    AddError(diagnostics, "TRT-E-LAYER-002",
                        string.Format(CultureInfo.InvariantCulture, "层数超过上限 {0}。", MaxLayers));
                    return null;
                }
                for (int i = 0; i < spec.ZValues.Count; i++)
                {
                    double z = spec.ZValues[i];
                    if (!GeometryMath.IsFinite(z))
                    {
                        AddError(diagnostics, "TRT-E-LAYER-003",
                            string.Format(CultureInfo.InvariantCulture, "绝对 Z 列表第 {0} 项非有限值。", i), i);
                        return null;
                    }
                    result.Add(z);
                }
                return result; // v1 严格按输入顺序，不自动排序
            }

            if (spec.Mode == LayerMode.Incremental)
            {
                if (spec.ZCount < 1 || spec.ZCount > MaxLayers)
                {
                    AddError(diagnostics, "TRT-E-LAYER-004",
                        string.Format(CultureInfo.InvariantCulture, "ZCount 必须在 1..{0} 之间。", MaxLayers));
                    return null;
                }
                if (!GeometryMath.IsFinite(spec.Z0) || !GeometryMath.IsFinite(spec.ZStep))
                {
                    AddError(diagnostics, "TRT-E-LAYER-005", "增量层参数 Z0/ZStep 必须为有限值。");
                    return null;
                }
                for (int i = 0; i < spec.ZCount; i++)
                {
                    double z = spec.Z0 + i * spec.ZStep;
                    if (!GeometryMath.IsFinite(z))
                    {
                        AddError(diagnostics, "TRT-E-LAYER-005", "增量层计算结果出现非有限值。", i);
                        return null;
                    }
                    result.Add(z);
                }
                return result; // 保持 z0 + i*zStep 的现有语义
            }

            AddError(diagnostics, "TRT-E-LAYER-006", "未知的层模式。");
            return null;
        }

        private static List<ValidatedCurve> NormalizeCurves(
            IReadOnlyList<TrajectoryCurve> input,
            PlanOptions options,
            List<PlanDiagnostic> diagnostics)
        {
            var result = new List<ValidatedCurve>();
            bool fatal = false;

            for (int i = 0; i < input.Count; i++)
            {
                TrajectoryCurve curve = input[i];
                string id = curve == null || string.IsNullOrEmpty(curve.Id)
                    ? string.Format(CultureInfo.InvariantCulture, "curve[{0}]", i)
                    : curve.Id;

                if (curve == null || curve.Points == null || curve.Points.Count == 0)
                {
                    AddWarning(diagnostics, "TRT-W-GEOM-002",
                        string.Format(CultureInfo.InvariantCulture, "轨迹 {0} 为空，已跳过。", id), null, id);
                    continue;
                }

                bool hasNonFinite = false;
                for (int p = 0; p < curve.Points.Count; p++)
                {
                    if (!curve.Points[p].IsFinite)
                    {
                        AddError(diagnostics, "TRT-E-GEOM-001",
                            string.Format(CultureInfo.InvariantCulture, "轨迹 {0} 的第 {1} 个点包含非有限坐标。", id, p),
                            null, id);
                        hasNonFinite = true;
                        break;
                    }
                }
                if (hasNonFinite)
                {
                    fatal = true;
                    continue;
                }

                var ordered = new List<Point2>(curve.Points.Count);
                if (curve.Reverse)
                {
                    for (int p = curve.Points.Count - 1; p >= 0; p--)
                    {
                        ordered.Add(curve.Points[p]);
                    }
                }
                else
                {
                    for (int p = 0; p < curve.Points.Count; p++)
                    {
                        ordered.Add(curve.Points[p]);
                    }
                }

                var cleaned = new List<Point2>(ordered.Count);
                int duplicates = 0;
                for (int p = 0; p < ordered.Count; p++)
                {
                    if (cleaned.Count == 0
                        || GeometryMath.Distance2(cleaned[cleaned.Count - 1], ordered[p]) > options.DuplicateToleranceMm)
                    {
                        cleaned.Add(ordered[p]);
                    }
                    else
                    {
                        duplicates++;
                    }
                }
                if (duplicates > 0)
                {
                    AddWarning(diagnostics, "TRT-W-GEOM-001",
                        string.Format(CultureInfo.InvariantCulture,
                            "轨迹 {0} 去除了 {1} 个相邻重复点。", id, duplicates), null, id);
                }

                if (cleaned.Count < 2)
                {
                    AddWarning(diagnostics, "TRT-W-GEOM-002",
                        string.Format(CultureInfo.InvariantCulture,
                            "轨迹 {0} 有效点不足 2 个，已跳过。", id), null, id);
                    continue;
                }

                bool closed = curve.Closed
                    || GeometryMath.Distance2(cleaned[0], cleaned[cleaned.Count - 1]) <= Math.Max(options.DuplicateToleranceMm, 1e-9);
                result.Add(new ValidatedCurve { Id = id, Points = cleaned, Closed = closed });
            }

            if (fatal)
            {
                result.Clear();
            }
            return result;
        }

        private sealed class EntryPlan
        {
            public Point3 SafeStart;
            public List<Motion> Motions = new List<Motion>();
        }

        private static void ValidateSafety(MachiningParams p, List<ValidatedCurve> curves,
            List<PlanDiagnostic> diagnostics)
        {
            if (!GeometryMath.IsFinite(p.SafeClearance) || p.SafeClearance <= 0.0)
            {
                AddError(diagnostics, "TRT-E-SAFE-001", "SafeClearance 必须为大于 0 的有限值。");
            }

            bool hasClosed = curves.Exists(c => c.Closed);
            bool hasOpen = curves.Exists(c => !c.Closed);

            if (hasClosed)
            {
                if (p.ClosedEntry == EntryKind.Arc || p.ClosedEntry == EntryKind.Linear)
                {
                    AddError(diagnostics, "TRT-E-ENTRY-001", "封闭曲线不支持 Arc/Linear 进刀，请用 Helix/Plunge/Ramp。");
                }
                else if (p.ClosedEntry == EntryKind.Helix)
                {
                    if (!GeometryMath.IsFinite(p.HelixRadius) || p.HelixRadius <= 0.0)
                    {
                        AddError(diagnostics, "TRT-E-ENTRY-001", "HelixRadius 必须为大于 0 的有限值。");
                    }
                    if (!GeometryMath.IsFinite(p.HelixPitch) || p.HelixPitch <= 0.0)
                    {
                        AddError(diagnostics, "TRT-E-ENTRY-001", "HelixPitch 必须为大于 0 的有限值。");
                    }
                }
                else if (p.ClosedEntry == EntryKind.Ramp)
                {
                    if (!GeometryMath.IsFinite(p.RampAngleDeg) || p.RampAngleDeg <= 0.0 || p.RampAngleDeg >= 90.0)
                    {
                        AddError(diagnostics, "TRT-E-ENTRY-001", "RampAngleDeg 必须在 (0, 90) 度内。");
                    }
                }
                else if (p.ClosedEntry == EntryKind.None)
                {
                    AddInfo(diagnostics, "TRT-I-ENTRY-002", "封闭进刀未配置（None），按安全策略使用 Plunge。");
                }
            }

            if (hasOpen)
            {
                if (p.OpenEntry == EntryKind.Helix || p.OpenEntry == EntryKind.Ramp)
                {
                    AddError(diagnostics, "TRT-E-ENTRY-001", "开放曲线不支持 Helix/Ramp 进刀，请用 Arc/Linear/Plunge。");
                }
                else if (p.OpenEntry == EntryKind.Arc)
                {
                    if (!GeometryMath.IsFinite(p.ArcRadius) || p.ArcRadius <= 0.0)
                    {
                        AddError(diagnostics, "TRT-E-ENTRY-001", "ArcRadius 必须为大于 0 的有限值。");
                    }
                }
                else if (p.OpenEntry == EntryKind.Linear)
                {
                    if (!GeometryMath.IsFinite(p.LeadInLength) || p.LeadInLength <= 0.0)
                    {
                        AddError(diagnostics, "TRT-E-ENTRY-001", "LeadInLength 必须为大于 0 的有限值。");
                    }
                }
                else if (p.OpenEntry == EntryKind.None)
                {
                    AddInfo(diagnostics, "TRT-I-ENTRY-002", "开放进刀未配置（None），按安全策略使用 Plunge。");
                }
            }
        }

        /// <summary>
        /// v1.5 安全模式（SchemaVersion=2）：
        ///   安全 Z = 最高层 Z + SafeClearance；每个 CutPath 前有 Entry/Plunge，后有垂直 Retract 到安全 Z；
        ///   路径/层之间先 Retract，再 Rapid 到下一个 Entry 的安全起点；不再直接进给跨路径/跨层。
        /// </summary>
        private static PlanResult PlanSafe(PlanRequest request, List<double> layers, List<ValidatedCurve> curves,
            List<PlanDiagnostic> diagnostics, CancellationToken ct)
        {
            MachiningParams p = request.Params;
            PlanOptions options = request.Options ?? new PlanOptions();
            ValidateSafety(p, curves, diagnostics);
            if (HasErrors(diagnostics))
            {
                return Fail(diagnostics);
            }

            int pathCount = layers.Count * curves.Count;
            long cutMoveCount = 0;
            for (int i = 0; i < curves.Count; i++)
            {
                cutMoveCount += (long)(curves[i].Points.Count - 1) * layers.Count;
            }
            // 每个 CutPath 最多 2 条 Entry/Plunge + 1 条 Retract；路径之间最多 1 条 Rapid。
            long upperBound = cutMoveCount + (long)pathCount * 3L + Math.Max(0, pathCount - 1);
            if (upperBound > options.MaxMotions)
            {
                AddError(diagnostics, "TRT-E-LIMIT-001",
                    string.Format(CultureInfo.InvariantCulture,
                        "运动数上界 {0} 超过 MaxMotions={1}。", upperBound, options.MaxMotions));
                return Fail(diagnostics);
            }

            double maxLayerZ = layers[0];
            for (int i = 1; i < layers.Count; i++)
            {
                if (layers[i] > maxLayerZ) maxLayerZ = layers[i];
            }
            double safeZ = maxLayerZ + p.SafeClearance;

            var motions = new List<Motion>((int)Math.Min(upperBound, int.MaxValue));
            int sequence = 0;
            int pathIndex = 0;
            Point3? current = null;

            for (int layerIndex = 0; layerIndex < layers.Count; layerIndex++)
            {
                ct.ThrowIfCancellationRequested();
                double z = layers[layerIndex];
                for (int curveIndex = 0; curveIndex < curves.Count; curveIndex++)
                {
                    ValidatedCurve curve = curves[curveIndex];
                    EntryPlan entry = BuildEntry(curve, z, safeZ, p, layerIndex, pathIndex, ref sequence);

                    if (current.HasValue
                        && GeometryMath.Distance3(current.Value, entry.SafeStart) > ContinuityTolerance)
                    {
                        motions.Add(new Motion
                        {
                            Type = MotionType.Rapid,
                            Role = MotionRole.Link,
                            Start = current.Value,
                            End = entry.SafeStart,
                            ToolAxis = Vec3.UnitZ,
                            Feed = null,
                            Context = NextContext(ref sequence, layerIndex, -1, null)
                        });
                    }

                    motions.AddRange(entry.Motions);

                    Point3 cutEnd = new Point3(curve.Points[0].X, curve.Points[0].Y, z);
                    for (int pointIndex = 0; pointIndex < curve.Points.Count - 1; pointIndex++)
                    {
                        var start = new Point3(curve.Points[pointIndex].X, curve.Points[pointIndex].Y, z);
                        var end = new Point3(curve.Points[pointIndex + 1].X, curve.Points[pointIndex + 1].Y, z);
                        motions.Add(new Motion
                        {
                            Type = MotionType.Linear,
                            Role = MotionRole.Cut,
                            Start = start,
                            End = end,
                            ToolAxis = Vec3.UnitZ,
                            Feed = p.CutFeed,
                            Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                        });
                        cutEnd = end;
                    }

                    var retractEnd = new Point3(cutEnd.X, cutEnd.Y, safeZ);
                    motions.Add(new Motion
                    {
                        Type = MotionType.Rapid,
                        Role = MotionRole.Retract,
                        Start = cutEnd,
                        End = retractEnd,
                        ToolAxis = Vec3.UnitZ,
                        Feed = null,
                        Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                    });

                    current = retractEnd;
                    pathIndex++;
                }
            }

            for (int i = 0; i < motions.Count; i++)
            {
                motions[i].Context.Sequence = i;
            }

            if (!VerifyMotions(motions, layers, diagnostics))
            {
                return Fail(diagnostics);
            }

            var metrics = BuildMetrics(motions, layers.Count, curves.Count);
            double cutLength = 0.0, linkLength = 0.0, rapidLength = 0.0, totalLength = 0.0;
            int cutMoves = 0, linkMoves = 0, rapidMoves = 0;
            foreach (Motion motion in motions)
            {
                double len = MotionLength(motion);
                totalLength += len;
                if (motion.Role == MotionRole.Cut)
                {
                    cutLength += len;
                    cutMoves++;
                }
                else if (motion.Type == MotionType.Rapid)
                {
                    rapidLength += len;
                    rapidMoves++;
                }
                else
                {
                    linkLength += len;
                    linkMoves++;
                }
            }
            metrics.CutLength = cutLength;
            metrics.LinkLength = linkLength;
            metrics.RapidLength = rapidLength;
            metrics.TotalLength = totalLength;
            metrics.LayerCount = layers.Count;
            metrics.CurveCount = curves.Count;
            metrics.CutMoveCount = cutMoves;
            metrics.LinkMoveCount = linkMoves;
            metrics.RapidMoveCount = rapidMoves;
            metrics.MotionCount = motions.Count;

            AddWarning(diagnostics, "TRT-W-SAFETY-002",
                "v1.5 已启用安全高度/抬刀/进退刀，但引擎未做毛坯、夹具碰撞和过切校验；上机前仍须 NX 仿真/试切确认。");

            return new PlanResult
            {
                Success = true,
                Motions = motions.ToArray(),
                Metrics = metrics,
                Diagnostics = diagnostics.ToArray()
            };
        }

        private static EntryPlan BuildEntry(ValidatedCurve curve, double z, double safeZ, MachiningParams p,
            int layerIndex, int pathIndex, ref int sequence)
        {
            var plan = new EntryPlan();
            Point2 p0 = curve.Points[0];
            Point2 p1 = curve.Points[1];
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double segmentLength = Math.Sqrt(dx * dx + dy * dy);
            double ux = dx / segmentLength;
            double uy = dy / segmentLength;
            var first = new Point3(p0.X, p0.Y, z);
            EntryKind kind = curve.Closed ? p.ClosedEntry : p.OpenEntry;
            if (kind == EntryKind.None) kind = EntryKind.Plunge;

            if (kind == EntryKind.Helix && curve.Closed)
            {
                // 从安全 Z 以螺旋方式下到首点；圆心在首点 +X 半径处，逆时针，结束在首点。
                double radius = p.HelixRadius;
                double height = safeZ - z;
                double turns = height / p.HelixPitch;
                double sweepDeg = turns * 360.0;
                double cx = p0.X + radius;
                double cy = p0.Y;
                double thetaEnd = Math.PI;
                double thetaStart = thetaEnd - sweepDeg * Math.PI / 180.0;
                double sx = cx + radius * Math.Cos(thetaStart);
                double sy = cy + radius * Math.Sin(thetaStart);
                var start = new Point3(sx, sy, safeZ);
                plan.SafeStart = start;
                plan.Motions.Add(new Motion
                {
                    Type = MotionType.Helix,
                    Role = MotionRole.Entry,
                    Start = start,
                    End = first,
                    ToolAxis = Vec3.UnitZ,
                    Feed = p.LeadFeed,
                    Arc = new ArcSpec
                    {
                        Center = new Point3(cx, cy, z),
                        Radius = radius,
                        Clockwise = false,
                        SweepDeg = sweepDeg,
                        Pitch = -p.HelixPitch,
                        Tolerance = 0.01
                    },
                    Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                });
                return plan;
            }

            if (kind == EntryKind.Ramp && curve.Closed)
            {
                double angleRad = p.RampAngleDeg * Math.PI / 180.0;
                double horizontal = (safeZ - z) / Math.Tan(angleRad);
                var start = new Point3(p0.X - ux * horizontal, p0.Y - uy * horizontal, safeZ);
                plan.SafeStart = start;
                plan.Motions.Add(new Motion
                {
                    Type = MotionType.Linear,
                    Role = MotionRole.Entry,
                    Start = start,
                    End = first,
                    ToolAxis = Vec3.UnitZ,
                    Feed = p.LeadFeed,
                    Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                });
                return plan;
            }

            if (kind == EntryKind.Arc && !curve.Closed)
            {
                double radius = p.ArcRadius;
                double nx = -uy;
                double ny = ux;
                double cx = p0.X + nx * radius;
                double cy = p0.Y + ny * radius;
                double sx = p0.X - ux * radius + nx * radius;
                double sy = p0.Y - uy * radius + ny * radius;
                var safeStart = new Point3(sx, sy, safeZ);
                var leadStart = new Point3(sx, sy, z);
                plan.SafeStart = safeStart;
                plan.Motions.Add(new Motion
                {
                    Type = MotionType.Linear,
                    Role = MotionRole.Plunge,
                    Start = safeStart,
                    End = leadStart,
                    ToolAxis = Vec3.UnitZ,
                    Feed = p.PlungeFeed,
                    Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                });
                plan.Motions.Add(new Motion
                {
                    Type = MotionType.Arc,
                    Role = MotionRole.Entry,
                    Start = leadStart,
                    End = first,
                    ToolAxis = Vec3.UnitZ,
                    Feed = p.LeadFeed,
                    Arc = new ArcSpec
                    {
                        Center = new Point3(cx, cy, z),
                        Radius = radius,
                        Clockwise = false,
                        SweepDeg = 90.0,
                        Pitch = 0.0,
                        Tolerance = 0.01
                    },
                    Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                });
                return plan;
            }

            if (kind == EntryKind.Linear && !curve.Closed)
            {
                var safeStart = new Point3(p0.X - ux * p.LeadInLength, p0.Y - uy * p.LeadInLength, safeZ);
                var leadStart = new Point3(safeStart.X, safeStart.Y, z);
                plan.SafeStart = safeStart;
                plan.Motions.Add(new Motion
                {
                    Type = MotionType.Linear,
                    Role = MotionRole.Plunge,
                    Start = safeStart,
                    End = leadStart,
                    ToolAxis = Vec3.UnitZ,
                    Feed = p.PlungeFeed,
                    Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                });
                plan.Motions.Add(new Motion
                {
                    Type = MotionType.Linear,
                    Role = MotionRole.Entry,
                    Start = leadStart,
                    End = first,
                    ToolAxis = Vec3.UnitZ,
                    Feed = p.LeadFeed,
                    Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
                });
                return plan;
            }

            // Plunge（也用于 None/未知组合的最终兜底；非法组合已在 ValidateSafety 拦截）。
            var plungeStart = new Point3(p0.X, p0.Y, safeZ);
            plan.SafeStart = plungeStart;
            plan.Motions.Add(new Motion
            {
                Type = MotionType.Linear,
                Role = MotionRole.Plunge,
                Start = plungeStart,
                End = first,
                ToolAxis = Vec3.UnitZ,
                Feed = p.PlungeFeed,
                Context = NextContext(ref sequence, layerIndex, pathIndex, curve.Id)
            });
            return plan;
        }

        private static MotionContext NextContext(ref int sequence, int layerIndex, int pathIndex, string curveId)
        {
            return new MotionContext
            {
                Sequence = sequence++,
                LayerIndex = layerIndex,
                PathIndex = pathIndex,
                CurveId = curveId
            };
        }

        private static double MotionLength(Motion motion)
        {
            if ((motion.Type == MotionType.Arc || motion.Type == MotionType.Helix) && motion.Arc != null)
            {
                double arcLength = motion.Arc.Radius * Math.Abs(motion.Arc.SweepDeg) * Math.PI / 180.0;
                if (motion.Type == MotionType.Helix)
                {
                    double dz = motion.End.Z - motion.Start.Z;
                    return Math.Sqrt(arcLength * arcLength + dz * dz);
                }
                return arcLength;
            }
            return GeometryMath.Distance3(motion.Start, motion.End);
        }

        private static bool ValidateArcMotion(Motion motion, int index, List<PlanDiagnostic> diagnostics)
        {
            ArcSpec arc = motion.Arc;
            if (arc == null)
            {
                AddError(diagnostics, "TRT-E-VERIFY-001",
                    string.Format(CultureInfo.InvariantCulture, "第 {0} 条 Arc/Helix 运动缺少 ArcSpec。", index));
                return false;
            }
            if (!arc.Center.IsFinite || !GeometryMath.IsFinite(arc.Radius) || arc.Radius <= 0.0
                || !GeometryMath.IsFinite(arc.SweepDeg) || arc.SweepDeg <= 0.0
                || !GeometryMath.IsFinite(arc.Pitch)
                || !GeometryMath.IsFinite(arc.Tolerance) || arc.Tolerance < 0.0)
            {
                AddError(diagnostics, "TRT-E-VERIFY-001",
                    string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动的圆弧/螺旋参数无效。", index));
                return false;
            }

            double rStart = Math.Sqrt(
                Math.Pow(motion.Start.X - arc.Center.X, 2) + Math.Pow(motion.Start.Y - arc.Center.Y, 2));
            double rEnd = Math.Sqrt(
                Math.Pow(motion.End.X - arc.Center.X, 2) + Math.Pow(motion.End.Y - arc.Center.Y, 2));
            if (Math.Abs(rStart - arc.Radius) > 1e-4 || Math.Abs(rEnd - arc.Radius) > 1e-4)
            {
                AddError(diagnostics, "TRT-E-VERIFY-001",
                    string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动的圆弧半径与起终点不一致。", index));
                return false;
            }

            if (motion.Type == MotionType.Arc)
            {
                if (Math.Abs(motion.Start.Z - motion.End.Z) > 1e-6)
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条圆弧运动起终点 Z 不一致。", index));
                    return false;
                }
            }
            else
            {
                double turns = arc.SweepDeg / 360.0;
                double dz = motion.End.Z - motion.Start.Z;
                if (Math.Abs(dz - arc.Pitch * turns) > 1e-4)
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条螺旋运动的 Z 下降量与螺距/圈数不一致。", index));
                    return false;
                }
            }
            return true;
        }

        private static bool VerifyMotions(
            List<Motion> motions,
            List<double> layers,
            List<PlanDiagnostic> diagnostics)
        {
            bool ok = true;
            for (int i = 0; i < motions.Count; i++)
            {
                Motion motion = motions[i];
                if (!motion.Start.IsFinite || !motion.End.IsFinite)
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动坐标非有限值。", i));
                    ok = false;
                    continue;
                }
                if (motion.Context == null
                    || motion.Context.LayerIndex < 0
                    || motion.Context.LayerIndex >= layers.Count
                    || motion.Context.Sequence != i)
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动的上下文无效。", i));
                    ok = false;
                    continue;
                }
                if (motion.Type == MotionType.Arc || motion.Type == MotionType.Helix)
                {
                    if (!ValidateArcMotion(motion, i, diagnostics)) ok = false;
                }
                else if (motion.Type != MotionType.Linear && motion.Type != MotionType.Rapid)
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动的类型无效。", i));
                    ok = false;
                }
                if (motion.Feed.HasValue
                    && (!GeometryMath.IsFinite(motion.Feed.Value) || motion.Feed.Value < 0.0))
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动的进给无效。", i));
                    ok = false;
                }
                if (motion.Role == MotionRole.Cut)
                {
                    if (motion.Type != MotionType.Linear)
                    {
                        AddError(diagnostics, "TRT-E-VERIFY-001",
                            string.Format(CultureInfo.InvariantCulture, "第 {0} 条切削运动不是 Linear。", i));
                        ok = false;
                    }
                    double z = layers[motion.Context.LayerIndex];
                    if (Math.Abs(motion.Start.Z - z) > ContinuityTolerance
                        || Math.Abs(motion.End.Z - z) > ContinuityTolerance)
                    {
                        AddError(diagnostics, "TRT-E-VERIFY-001",
                            string.Format(CultureInfo.InvariantCulture, "第 {0} 条切削运动的 Z 与层不一致。", i));
                        ok = false;
                    }
                }
                if (i > 0
                    && GeometryMath.Distance3(motions[i - 1].End, motion.Start) > ContinuityTolerance)
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动与上一条不连续。", i));
                    ok = false;
                }
            }
            return ok;
        }

        private static PlanMetrics BuildMetrics(List<Motion> motions, int layerCount, int curveCount)
        {
            var metrics = new PlanMetrics { LayerCount = layerCount, CurveCount = curveCount };
            if (motions.Count == 0)
            {
                return metrics;
            }

            double minX = motions[0].Start.X, maxX = motions[0].Start.X;
            double minY = motions[0].Start.Y, maxY = motions[0].Start.Y;
            double minZ = motions[0].Start.Z, maxZ = motions[0].Start.Z;
            for (int i = 0; i < motions.Count; i++)
            {
                Point3[] points = { motions[i].Start, motions[i].End };
                for (int p = 0; p < points.Length; p++)
                {
                    if (points[p].X < minX) minX = points[p].X;
                    if (points[p].X > maxX) maxX = points[p].X;
                    if (points[p].Y < minY) minY = points[p].Y;
                    if (points[p].Y > maxY) maxY = points[p].Y;
                    if (points[p].Z < minZ) minZ = points[p].Z;
                    if (points[p].Z > maxZ) maxZ = points[p].Z;
                }
            }
            metrics.MinX = minX;
            metrics.MaxX = maxX;
            metrics.MinY = minY;
            metrics.MaxY = maxY;
            metrics.MinZ = minZ;
            metrics.MaxZ = maxZ;
            return metrics;
        }

        private static bool HasErrors(List<PlanDiagnostic> diagnostics)
        {
            for (int i = 0; i < diagnostics.Count; i++)
            {
                if (diagnostics[i].Severity == DiagnosticSeverity.Error)
                {
                    return true;
                }
            }
            return false;
        }

        private static PlanResult Fail(List<PlanDiagnostic> diagnostics)
        {
            return new PlanResult
            {
                Success = false,
                Motions = Array.Empty<Motion>(),
                Metrics = new PlanMetrics(),
                Diagnostics = diagnostics.ToArray()
            };
        }

        private static void AddError(List<PlanDiagnostic> diagnostics, string code, string message,
            int? layerIndex = null, string source = null)
        {
            diagnostics.Add(new PlanDiagnostic
            {
                Severity = DiagnosticSeverity.Error,
                Code = code,
                Message = message,
                LayerIndex = layerIndex,
                Source = source
            });
        }

        private static void AddWarning(List<PlanDiagnostic> diagnostics, string code, string message,
            int? layerIndex = null, string source = null)
        {
            diagnostics.Add(new PlanDiagnostic
            {
                Severity = DiagnosticSeverity.Warning,
                Code = code,
                Message = message,
                LayerIndex = layerIndex,
                Source = source
            });
        }

        private static void AddInfo(List<PlanDiagnostic> diagnostics, string code, string message)
        {
            diagnostics.Add(new PlanDiagnostic
            {
                Severity = DiagnosticSeverity.Info,
                Code = code,
                Message = message
            });
        }
    }
}
