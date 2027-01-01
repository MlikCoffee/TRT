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
        /// <summary>径向附加刀路数上限（防止一次生成爆炸数量的运动）。</summary>
        private const int MaxRadialPasses = 64;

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

            if (request.SchemaVersion != 1 && request.SchemaVersion != 2 && request.SchemaVersion != 3)
            {
                AddError(diagnostics, "TRT-E-INPUT-002",
                    string.Format(CultureInfo.InvariantCulture, "SchemaVersion 必须为 1、2 或 3，实际为 {0}。", request.SchemaVersion));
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
                ValidateRadial(request.Params.Radial, request.Params.Pattern, diagnostics);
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

            // 径向分层（附加刀路）：基准道次 + N 条等距平行道次。
            // 在这里展开，后续 v1 / v1.5 / v3 三条链路都按「多条曲线」正常走，
            // 每条附加道次同样有进刀/退刀/安全高度。
            RadialSpec radial = request.Params.Radial ?? new RadialSpec();
            if (radial.PassCount > 0)
            {
                curves = ExpandRadial(curves, radial, diagnostics);
                if (HasErrors(diagnostics))
                {
                    return Fail(diagnostics);
                }
            }

            if (request.SchemaVersion == 2)
            {
                return PlanSafe(request, layers, curves, diagnostics, ct);
            }
            if (request.SchemaVersion == 3)
            {
                return PlanSafeNx(request, layers, curves, diagnostics, ct);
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
            metrics.RadialPassCount = request.Params.Radial?.PassCount ?? 0;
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

        /// <summary>径向分层（附加刀路）参数校验。</summary>
        private static void ValidateRadial(RadialSpec radial, PatternKind pattern, List<PlanDiagnostic> diagnostics)
        {
            if (radial == null) return;

            if (radial.PassCount < 0)
            {
                AddError(diagnostics, "TRT-E-RADIAL-001",
                    string.Format(CultureInfo.InvariantCulture,
                        "径向附加刀路数必须 >= 0，实际为 {0}。", radial.PassCount));
                return;
            }

            if (radial.PassCount > MaxRadialPasses)
            {
                AddError(diagnostics, "TRT-E-RADIAL-002",
                    string.Format(CultureInfo.InvariantCulture,
                        "径向附加刀路数 {0} 超过上限 {1}。", radial.PassCount, MaxRadialPasses));
                return;
            }

            if (radial.PassCount == 0) return;

            if (!GeometryMath.IsFinite(radial.Step) || radial.Step <= 0.0)
            {
                AddError(diagnostics, "TRT-E-RADIAL-003",
                    string.Format(CultureInfo.InvariantCulture,
                        "径向步距必须为大于 0 的有限值，实际为 {0}。", radial.Step));
                return;
            }

            if (pattern != PatternKind.CurveTrace)
            {
                AddError(diagnostics, "TRT-E-RADIAL-004",
                    string.Format(CultureInfo.InvariantCulture,
                        "径向分层目前只支持 Pattern=CurveTrace（轮廓），实际为 {0}。", pattern));
            }
        }

        /// <summary>
        /// 把每条曲线展开成「基准道次 + N 条径向附加道次」。
        /// 第 i 条附加道次 = 原轨迹沿指定方向偏置 i × 步距。
        /// </summary>
        private static List<ValidatedCurve> ExpandRadial(List<ValidatedCurve> curves, RadialSpec radial,
            List<PlanDiagnostic> diagnostics)
        {
            var result = new List<ValidatedCurve>(curves.Count * (radial.PassCount + 1));
            double maxOffset = radial.Step * radial.PassCount;

            foreach (ValidatedCurve curve in curves)
            {
                result.Add(curve);

                // 轮廓自身尺度：用来判断偏移量是否过大（可能自交）
                double size = 0.0;
                if (curve.Points.Count >= 2)
                {
                    double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
                    for (int i = 0; i < curve.Points.Count; i++)
                    {
                        if (curve.Points[i].X < minX) minX = curve.Points[i].X;
                        if (curve.Points[i].X > maxX) maxX = curve.Points[i].X;
                        if (curve.Points[i].Y < minY) minY = curve.Points[i].Y;
                        if (curve.Points[i].Y > maxY) maxY = curve.Points[i].Y;
                    }
                    size = Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY));
                }

                for (int i = 1; i <= radial.PassCount; i++)
                {
                    double distance = radial.ToLeft ? radial.Step * i : -radial.Step * i;
                    List<Point2> pts = RadialOffset.Offset(curve.Points, curve.Closed, distance);
                    result.Add(new ValidatedCurve
                    {
                        Id = curve.Id + "#R" + i.ToString(CultureInfo.InvariantCulture),
                        Points = pts,
                        Closed = curve.Closed
                    });
                }

                if (size > 0.0 && maxOffset > size * 0.5)
                {
                    AddWarning(diagnostics, "TRT-W-RADIAL-001",
                        string.Format(CultureInfo.InvariantCulture,
                            "轨迹 {0} 的径向偏移量 {1} mm 超过自身尺寸的一半（{2} mm），附加刀路可能出现自交。",
                            curve.Id, Math.Round(maxOffset, 3), Math.Round(size, 3)), null, curve.Id);
                }
            }

            AddInfo(diagnostics, "TRT-I-RADIAL-001",
                string.Format(CultureInfo.InvariantCulture,
                    "径向分层：{0} 条附加刀路，步距 {1} mm，方向 {2}；道次总数 {3}。",
                    radial.PassCount, Math.Round(radial.Step, 3), radial.ToLeft ? "左" : "右", result.Count));

            return result;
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
            metrics.RadialPassCount = request.Params.Radial?.PassCount ?? 0;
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

        // ==================================================================
        // v3：NX 风格进刀/退刀（SchemaVersion=3）——见 TRT\非切削移动-v3契约.md
        // ==================================================================

        private sealed class NxEntryPlan
        {
            public Point3 SafeStart;
            public double TopZ;
            public List<Motion> Motions = new List<Motion>();
            public List<Point2> CutPoints;
        }

        private enum NxExitShape
        {
            Lift,
            Linear,
            Arc,
            Helix,
            RampOnShape
        }

        private static PlanResult PlanSafeNx(PlanRequest request, List<double> layers, List<ValidatedCurve> curves,
            List<PlanDiagnostic> diagnostics, CancellationToken ct)
        {
            MachiningParams p = request.Params;
            PlanOptions options = request.Options ?? new PlanOptions();
            EngageSpec eng = p.Engage ?? new EngageSpec();
            RetractSpec ret = p.Retract ?? new RetractSpec();
            ValidateNxParams(request.Tool, p, eng, ret, diagnostics);
            if (HasErrors(diagnostics))
            {
                return Fail(diagnostics);
            }

            int maxPoints = 0;
            for (int i = 0; i < curves.Count; i++)
            {
                if (curves[i].Points.Count > maxPoints) maxPoints = curves[i].Points.Count;
            }
            long pathCount = (long)layers.Count * curves.Count;
            long upperBound = pathCount * ((long)maxPoints + 12L);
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
                    bool isLastPath = layerIndex == layers.Count - 1 && curveIndex == curves.Count - 1;

                    EngageKind kind = ResolveNxEngageKind(eng, curve.Closed);
                    double topZ = ComputeNxEngageTopZ(kind, eng, z, layerIndex, layers, safeZ);
                    NxEntryPlan entry = BuildEntryNx(curve, z, safeZ, topZ, kind, eng, p, request.Tool,
                        layerIndex, pathIndex, ref sequence, diagnostics);

                    if (current.HasValue
                        && GeometryMath.Distance3(current.Value, entry.SafeStart) > ContinuityTolerance)
                    {
                        motions.Add(NxMotion(MotionType.Rapid, MotionRole.Link, current.Value, entry.SafeStart,
                            null, layerIndex, -1, null, ref sequence));
                    }

                    motions.AddRange(entry.Motions);

                    List<Point2> cutPts = entry.CutPoints;
                    Point3 cutEnd = new Point3(cutPts[0].X, cutPts[0].Y, z);
                    for (int k = 0; k + 1 < cutPts.Count; k++)
                    {
                        var start = new Point3(cutPts[k].X, cutPts[k].Y, z);
                        var end = new Point3(cutPts[k + 1].X, cutPts[k + 1].Y, z);
                        motions.Add(NxMotion(MotionType.Linear, MotionRole.Cut, start, end,
                            p.CutFeed, layerIndex, pathIndex, curve.Id, ref sequence));
                        cutEnd = end;
                    }

                    Point3 after = BuildRetractNx(motions, ref sequence, layerIndex, pathIndex, curve, cutPts,
                        cutEnd, z, safeZ, entry.TopZ, ret, eng, kind, isLastPath, p, request.Tool, diagnostics);
                    current = after;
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
            metrics.RadialPassCount = request.Params.Radial?.PassCount ?? 0;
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

        private static void ValidateNxParams(ToolSpec tool, MachiningParams p, EngageSpec eng, RetractSpec ret,
            List<PlanDiagnostic> diagnostics)
        {
            if (!GeometryMath.IsFinite(p.SafeClearance) || p.SafeClearance <= 0.0)
            {
                AddError(diagnostics, "TRT-E-SAFE-001", "SafeClearance 必须为大于 0 的有限值。");
            }
            if (eng == null)
            {
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage 不能为空。");
                return;
            }
            if (ret == null)
            {
                AddError(diagnostics, "TRT-E-ENTRY-001", "Retract 不能为空。");
                return;
            }

            if (!Enum.IsDefined(typeof(EngageKind), eng.Closed) || !Enum.IsDefined(typeof(EngageKind), eng.Open))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.Closed/Open 不是有效的进刀类型。");
            }
            if (!(eng.Closed == EngageKind.SameAsOpen || eng.Closed == EngageKind.Helix
                  || eng.Closed == EngageKind.RampOnShape || eng.Closed == EngageKind.Plunge
                  || eng.Closed == EngageKind.None))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001",
                    "Engage.Closed 只支持 与开放区域相同/螺旋/沿形状斜进刀/插削/无，实际为 " + eng.Closed + "。");
            }
            if (!(eng.Open == EngageKind.SameAsClosed || eng.Open == EngageKind.Linear
                  || eng.Open == EngageKind.LinearRelativeToCut || eng.Open == EngageKind.Arc
                  || eng.Open == EngageKind.None))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001",
                    "Engage.Open 只支持 与封闭区域相同/线性/线性-相对于切削/圆弧/无，实际为 " + eng.Open + "。");
            }
            if (eng.Closed == EngageKind.SameAsOpen && eng.Open == EngageKind.SameAsClosed)
            {
                AddError(diagnostics, "TRT-E-ENTRY-001",
                    "Engage.Closed=与开放区域相同 与 Engage.Open=与封闭区域相同 互相引用，无法确定进刀类型。");
            }
            if (!Enum.IsDefined(typeof(RetractKind), ret.Type))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001", "Retract.Type 不是有效的退刀类型。");
            }
            if (!Enum.IsDefined(typeof(FinalRetractKind), ret.FinalType))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001", "Retract.FinalType 不是有效的最终退刀类型。");
            }
            if (!Enum.IsDefined(typeof(HeightFromKind), eng.HeightFrom))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.HeightFrom 不是有效的高度起点。");
            }
            if (!Enum.IsDefined(typeof(ValueUnit), eng.HelixDiameterUnit)
                || !Enum.IsDefined(typeof(ValueUnit), eng.ArcRadiusUnit)
                || !Enum.IsDefined(typeof(ValueUnit), eng.LeadLengthUnit)
                || !Enum.IsDefined(typeof(ValueUnit), ret.LengthUnit)
                || !Enum.IsDefined(typeof(ValueUnit), ret.ArcRadiusUnit))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001", "尺寸单位无效（只支持 Millimeter/ToolPercent）。");
            }

            if (!GeometryMath.IsFinite(eng.HelixDiameter) || eng.HelixDiameter <= 0.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.HelixDiameter（螺旋直径）必须为大于 0 的有限值。");
            if (!GeometryMath.IsFinite(eng.RampAngleDeg) || eng.RampAngleDeg <= 0.0 || eng.RampAngleDeg >= 90.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.RampAngleDeg（斜坡角）必须在 0~90 度之间。");
            if (!GeometryMath.IsFinite(eng.Height) || eng.Height < 0.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.Height（高度）必须为非负有限值。");
            if (!GeometryMath.IsFinite(eng.ArcRadius) || eng.ArcRadius <= 0.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.ArcRadius（圆弧半径）必须为大于 0 的有限值。");
            if (!GeometryMath.IsFinite(eng.ArcAngleDeg) || eng.ArcAngleDeg <= 0.0 || eng.ArcAngleDeg > 180.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.ArcAngleDeg（圆弧角度）必须在 0~180 度之间。");
            if (!GeometryMath.IsFinite(eng.LeadLength) || eng.LeadLength <= 0.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Engage.LeadLength（线性进刀长度）必须为大于 0 的有限值。");
            if (!GeometryMath.IsFinite(ret.Length) || ret.Length <= 0.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Retract.Length（退刀线性长度）必须为大于 0 的有限值。");
            if (!GeometryMath.IsFinite(ret.ArcRadius) || ret.ArcRadius <= 0.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Retract.ArcRadius（退刀圆弧半径）必须为大于 0 的有限值。");
            if (!GeometryMath.IsFinite(ret.ArcAngleDeg) || ret.ArcAngleDeg <= 0.0 || ret.ArcAngleDeg > 180.0)
                AddError(diagnostics, "TRT-E-ENTRY-001", "Retract.ArcAngleDeg（退刀圆弧角度）必须在 0~180 度之间。");

            bool usesPercent = eng.HelixDiameterUnit == ValueUnit.ToolPercent
                || eng.ArcRadiusUnit == ValueUnit.ToolPercent
                || eng.LeadLengthUnit == ValueUnit.ToolPercent
                || ret.LengthUnit == ValueUnit.ToolPercent
                || ret.ArcRadiusUnit == ValueUnit.ToolPercent;
            if (usesPercent && (tool == null || !GeometryMath.IsFinite(tool.Diameter) || tool.Diameter <= 0.0))
            {
                AddError(diagnostics, "TRT-E-ENTRY-001",
                    "进退刀参数使用了 %刀具 单位，但当前刀具直径无效（Tool.Diameter="
                    + (tool == null ? "null" : tool.Diameter.ToString("0.###", CultureInfo.InvariantCulture)) + "）；请检查当前刀或改用 mm。");
            }
        }

        private static EngageKind ResolveNxEngageKind(EngageSpec eng, bool closed)
        {
            if (closed)
            {
                return eng.Closed == EngageKind.SameAsOpen ? eng.Open : eng.Closed;
            }
            return eng.Open == EngageKind.SameAsClosed ? eng.Closed : eng.Open;
        }

        private static double ComputeNxEngageTopZ(EngageKind kind, EngageSpec eng, double z, int layerIndex,
            List<double> layers, double safeZ)
        {
            if (kind == EngageKind.None)
            {
                return z;
            }
            double baseZ = z;
            if (kind == EngageKind.Helix || kind == EngageKind.RampOnShape || kind == EngageKind.Plunge)
            {
                if (eng.HeightFrom == HeightFromKind.PreviousLayer && layerIndex > 0)
                {
                    baseZ = layers[layerIndex - 1];
                }
            }
            return Clamp(baseZ + eng.Height, z, safeZ);
        }

        private static double ResolveNxValue(double value, ValueUnit unit, ToolSpec tool)
        {
            return unit == ValueUnit.ToolPercent ? value / 100.0 * tool.Diameter : value;
        }

        private static double PolylineLength(IReadOnlyList<Point2> pts)
        {
            double sum = 0.0;
            for (int i = 1; i < pts.Count; i++)
            {
                sum += GeometryMath.Distance2(pts[i - 1], pts[i]);
            }
            return sum;
        }

        private static double Clamp(double v, double min, double max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        private static Motion NxMotion(MotionType type, MotionRole role, Point3 start, Point3 end, double? feed,
            int layerIndex, int pathIndex, string curveId, ref int sequence, ArcSpec arc = null)
        {
            return new Motion
            {
                Type = type,
                Role = role,
                Start = start,
                End = end,
                ToolAxis = Vec3.UnitZ,
                Feed = feed,
                Arc = arc,
                Context = NextContext(ref sequence, layerIndex, pathIndex, curveId)
            };
        }

        private static NxEntryPlan BuildEntryNx(ValidatedCurve curve, double z, double safeZ, double topZ,
            EngageKind kind, EngageSpec eng, MachiningParams p, ToolSpec tool, int layerIndex, int pathIndex,
            ref int sequence, List<PlanDiagnostic> diagnostics)
        {
            var plan = new NxEntryPlan();
            Point2 p0 = curve.Points[0];
            Point2 p1 = curve.Points[1];
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double segLen = Math.Sqrt(dx * dx + dy * dy);
            double ux = dx / segLen;
            double uy = dy / segLen;
            double nx = -uy;
            double ny = ux;

            var engage = new List<Motion>();
            var cutPts = new List<Point2>(curve.Points);
            double effTopZ = topZ;
            Point2 entryXY = p0;
            double h = topZ - z;

            if (kind == EngageKind.Helix)
            {
                if (h > 1e-9)
                {
                    double diameter = ResolveNxValue(eng.HelixDiameter, eng.HelixDiameterUnit, tool);
                    double radius = diameter / 2.0;
                    double pitch = Math.PI * diameter * Math.Tan(eng.RampAngleDeg * Math.PI / 180.0);
                    double turns = h / pitch;
                    double sweepDeg = turns * 360.0;
                    double sweepRad = sweepDeg * Math.PI / 180.0;
                    double cx = p0.X + radius;
                    double cy = p0.Y;
                    double thetaEnd = Math.PI;
                    double thetaStart = thetaEnd - sweepRad;
                    double sx = cx + radius * Math.Cos(thetaStart);
                    double sy = cy + radius * Math.Sin(thetaStart);
                    entryXY = new Point2(sx, sy);
                    engage.Add(NxMotion(MotionType.Helix, MotionRole.Entry,
                        new Point3(sx, sy, topZ), new Point3(p0.X, p0.Y, z), p.LeadFeed,
                        layerIndex, pathIndex, curve.Id, ref sequence,
                        new ArcSpec
                        {
                            Center = new Point3(cx, cy, z),
                            Radius = radius,
                            Clockwise = false,
                            SweepDeg = sweepDeg,
                            Pitch = -pitch,
                            Tolerance = 0.01
                        }));
                }
                else
                {
                    effTopZ = z;
                }
            }
            else if (kind == EngageKind.RampOnShape)
            {
                if (h > 1e-9)
                {
                    double totalLen = PolylineLength(curve.Points);
                    double angleRad = eng.RampAngleDeg * Math.PI / 180.0;
                    double needL = h / Math.Tan(angleRad);
                    double L = needL;
                    if (L > totalLen)
                    {
                        L = totalLen * 0.95;
                        effTopZ = z + L * Math.Tan(angleRad);
                        AddWarning(diagnostics, "TRT-W-ENTRY-001",
                            string.Format(CultureInfo.InvariantCulture,
                                "轨迹 {0}：沿形状斜进刀空间不足（需要水平 {1:0.###}mm，曲线长 {2:0.###}mm），进刀高度已由 {3:0.###}mm 降为 {4:0.###}mm。",
                                curve.Id, needL, totalLen, h, effTopZ - z), layerIndex, curve.Id);
                    }
                    if (L > 1e-9 && effTopZ > z + 1e-9)
                    {
                        var cutList = new List<Point2>();
                        double remaining = L;
                        double hEff = effTopZ - z;
                        double consumed = 0.0;
                        double curX = p0.X, curY = p0.Y, curZ = effTopZ;
                        int i = 0;
                        while (remaining > 1e-9 && i < curve.Points.Count - 1)
                        {
                            Point2 a = curve.Points[i];
                            Point2 b = curve.Points[i + 1];
                            double seg = GeometryMath.Distance2(a, b);
                            if (seg <= 1e-12) { i++; continue; }
                            double step = Math.Min(seg, remaining);
                            double frac = step / seg;
                            double qx = a.X + (b.X - a.X) * frac;
                            double qy = a.Y + (b.Y - a.Y) * frac;
                            consumed += step;
                            double qz = effTopZ - hEff * Math.Min(1.0, consumed / L);
                            engage.Add(NxMotion(MotionType.Linear, MotionRole.Entry,
                                new Point3(curX, curY, curZ), new Point3(qx, qy, qz), p.LeadFeed,
                                layerIndex, pathIndex, curve.Id, ref sequence));
                            curX = qx; curY = qy; curZ = qz;
                            remaining -= step;
                            if (step < seg - 1e-9)
                            {
                                cutList.Add(new Point2(qx, qy));
                                for (int k = i + 1; k < curve.Points.Count; k++) cutList.Add(curve.Points[k]);
                                i = curve.Points.Count;
                            }
                            else
                            {
                                i++;
                            }
                        }
                        if (cutList.Count == 0)
                        {
                            cutList.Add(new Point2(curX, curY));
                            int startK = Math.Min(i + 1, curve.Points.Count);
                            for (int k = startK; k < curve.Points.Count; k++) cutList.Add(curve.Points[k]);
                        }
                        cutPts = cutList;
                    }
                    else
                    {
                        effTopZ = z;
                    }
                }
                else
                {
                    effTopZ = z;
                }
                entryXY = p0;
            }
            else if (kind == EngageKind.Plunge)
            {
                if (h > 1e-9)
                {
                    engage.Add(NxMotion(MotionType.Linear, MotionRole.Plunge,
                        new Point3(p0.X, p0.Y, topZ), new Point3(p0.X, p0.Y, z), p.PlungeFeed,
                        layerIndex, pathIndex, curve.Id, ref sequence));
                }
                else
                {
                    effTopZ = z;
                }
            }
            else if (kind == EngageKind.Linear || kind == EngageKind.LinearRelativeToCut)
            {
                double L = ResolveNxValue(eng.LeadLength, eng.LeadLengthUnit, tool);
                double sx = p0.X - ux * L;
                double sy = p0.Y - uy * L;
                entryXY = new Point2(sx, sy);
                if (h > 1e-9)
                {
                    engage.Add(NxMotion(MotionType.Linear, MotionRole.Plunge,
                        new Point3(sx, sy, topZ), new Point3(sx, sy, z), p.PlungeFeed,
                        layerIndex, pathIndex, curve.Id, ref sequence));
                }
                engage.Add(NxMotion(MotionType.Linear, MotionRole.Entry,
                    new Point3(sx, sy, z), new Point3(p0.X, p0.Y, z), p.LeadFeed,
                    layerIndex, pathIndex, curve.Id, ref sequence));
            }
            else if (kind == EngageKind.Arc)
            {
                double R = ResolveNxValue(eng.ArcRadius, eng.ArcRadiusUnit, tool);
                double phiDeg = eng.ArcAngleDeg;
                double phi = phiDeg * Math.PI / 180.0;
                double cx = p0.X + nx * R;
                double cy = p0.Y + ny * R;
                double thetaEnd = Math.Atan2(p0.Y - cy, p0.X - cx);
                double thetaStart = thetaEnd - phi;
                double sx = cx + R * Math.Cos(thetaStart);
                double sy = cy + R * Math.Sin(thetaStart);
                entryXY = new Point2(sx, sy);
                if (h > 1e-9)
                {
                    engage.Add(NxMotion(MotionType.Linear, MotionRole.Plunge,
                        new Point3(sx, sy, topZ), new Point3(sx, sy, z), p.PlungeFeed,
                        layerIndex, pathIndex, curve.Id, ref sequence));
                }
                engage.Add(NxMotion(MotionType.Arc, MotionRole.Entry,
                    new Point3(sx, sy, z), new Point3(p0.X, p0.Y, z), p.LeadFeed,
                    layerIndex, pathIndex, curve.Id, ref sequence,
                    new ArcSpec
                    {
                        Center = new Point3(cx, cy, z),
                        Radius = R,
                        Clockwise = false,
                        SweepDeg = phiDeg,
                        Pitch = 0.0,
                        Tolerance = 0.01
                    }));
            }
            else
            {
                // EngageKind.None（其他值已在 ValidateNxParams 拦截）
                effTopZ = z;
            }

            plan.SafeStart = new Point3(entryXY.X, entryXY.Y, safeZ);
            plan.TopZ = effTopZ;
            plan.CutPoints = cutPts;

            if (effTopZ < safeZ - 1e-9)
            {
                plan.Motions.Add(NxMotion(MotionType.Rapid, MotionRole.Link,
                    new Point3(entryXY.X, entryXY.Y, safeZ), new Point3(entryXY.X, entryXY.Y, effTopZ),
                    null, layerIndex, pathIndex, curve.Id, ref sequence));
            }
            plan.Motions.AddRange(engage);
            return plan;
        }

        private static Point3 BuildRetractNx(List<Motion> motions, ref int sequence, int layerIndex, int pathIndex,
            ValidatedCurve curve, List<Point2> cutPts, Point3 cutEnd, double z, double safeZ, double topZ,
            RetractSpec ret, EngageSpec eng, EngageKind engageKind, bool isLastPath, MachiningParams p,
            ToolSpec tool, List<PlanDiagnostic> diagnostics)
        {
            bool fromSameAsEngage = ret.Type == RetractKind.SameAsEngage;
            NxExitShape shape;
            if (isLastPath && ret.FinalType == FinalRetractKind.Lift)
            {
                shape = NxExitShape.Lift;
            }
            else if (fromSameAsEngage)
            {
                switch (engageKind)
                {
                    case EngageKind.Helix:
                        shape = NxExitShape.Helix;
                        break;
                    case EngageKind.RampOnShape:
                        shape = NxExitShape.RampOnShape;
                        break;
                    case EngageKind.Linear:
                    case EngageKind.LinearRelativeToCut:
                        shape = NxExitShape.Linear;
                        break;
                    case EngageKind.Arc:
                        shape = NxExitShape.Arc;
                        break;
                    default:
                        shape = NxExitShape.Lift;
                        break;
                }
            }
            else
            {
                switch (ret.Type)
                {
                    case RetractKind.Linear:
                        shape = NxExitShape.Linear;
                        break;
                    case RetractKind.Arc:
                        shape = NxExitShape.Arc;
                        break;
                    default:
                        shape = NxExitShape.Lift;
                        break;
                }
            }

            Point3 safeEnd = new Point3(cutEnd.X, cutEnd.Y, safeZ);

            if (shape == NxExitShape.Lift)
            {
                if (Math.Abs(cutEnd.Z - safeZ) > 1e-9)
                {
                    motions.Add(NxMotion(MotionType.Rapid, MotionRole.Retract,
                        cutEnd, safeEnd, null, layerIndex, pathIndex, curve.Id, ref sequence));
                }
                return safeEnd;
            }

            // 末段方向（切削折线；退化时用原曲线末段）
            double ux = 1.0, uy = 0.0;
            if (cutPts.Count >= 2)
            {
                double ddx = cutPts[cutPts.Count - 1].X - cutPts[cutPts.Count - 2].X;
                double ddy = cutPts[cutPts.Count - 1].Y - cutPts[cutPts.Count - 2].Y;
                double len = Math.Sqrt(ddx * ddx + ddy * ddy);
                if (len > 1e-12) { ux = ddx / len; uy = ddy / len; }
            }
            else if (curve.Points.Count >= 2)
            {
                double ddx = curve.Points[curve.Points.Count - 1].X - curve.Points[curve.Points.Count - 2].X;
                double ddy = curve.Points[curve.Points.Count - 1].Y - curve.Points[curve.Points.Count - 2].Y;
                double len = Math.Sqrt(ddx * ddx + ddy * ddy);
                if (len > 1e-12) { ux = ddx / len; uy = ddy / len; }
            }
            double nx = -uy;
            double ny = ux;

            if (shape == NxExitShape.Linear)
            {
                double L = fromSameAsEngage
                    ? ResolveNxValue(eng.LeadLength, eng.LeadLengthUnit, tool)
                    : ResolveNxValue(ret.Length, ret.LengthUnit, tool);
                var end = new Point3(cutEnd.X + ux * L, cutEnd.Y + uy * L, z);
                motions.Add(NxMotion(MotionType.Linear, MotionRole.Exit, cutEnd, end, null,
                    layerIndex, pathIndex, curve.Id, ref sequence));
                var safe = new Point3(end.X, end.Y, safeZ);
                motions.Add(NxMotion(MotionType.Rapid, MotionRole.Retract, end, safe, null,
                    layerIndex, pathIndex, curve.Id, ref sequence));
                return safe;
            }

            if (shape == NxExitShape.Arc)
            {
                double R = fromSameAsEngage
                    ? ResolveNxValue(eng.ArcRadius, eng.ArcRadiusUnit, tool)
                    : ResolveNxValue(ret.ArcRadius, ret.ArcRadiusUnit, tool);
                double phiDeg = fromSameAsEngage ? eng.ArcAngleDeg : ret.ArcAngleDeg;
                double phi = phiDeg * Math.PI / 180.0;
                double cx = cutEnd.X + nx * R;
                double cy = cutEnd.Y + ny * R;
                double thetaStart = Math.Atan2(cutEnd.Y - cy, cutEnd.X - cx);
                double thetaEnd = thetaStart + phi;
                var end = new Point3(cx + R * Math.Cos(thetaEnd), cy + R * Math.Sin(thetaEnd), z);
                motions.Add(NxMotion(MotionType.Arc, MotionRole.Exit, cutEnd, end, null,
                    layerIndex, pathIndex, curve.Id, ref sequence,
                    new ArcSpec
                    {
                        Center = new Point3(cx, cy, z),
                        Radius = R,
                        Clockwise = false,
                        SweepDeg = phiDeg,
                        Pitch = 0.0,
                        Tolerance = 0.01
                    }));
                var safe = new Point3(end.X, end.Y, safeZ);
                motions.Add(NxMotion(MotionType.Rapid, MotionRole.Retract, end, safe, null,
                    layerIndex, pathIndex, curve.Id, ref sequence));
                return safe;
            }

            if (shape == NxExitShape.Helix)
            {
                double diameter = ResolveNxValue(eng.HelixDiameter, eng.HelixDiameterUnit, tool);
                double radius = diameter / 2.0;
                double pitch = Math.PI * diameter * Math.Tan(eng.RampAngleDeg * Math.PI / 180.0);
                double h = topZ - z;
                if (h <= 1e-9)
                {
                    motions.Add(NxMotion(MotionType.Rapid, MotionRole.Retract, cutEnd, safeEnd, null,
                        layerIndex, pathIndex, curve.Id, ref sequence));
                    return safeEnd;
                }
                double turns = h / pitch;
                double sweepDeg = turns * 360.0;
                double sweepRad = sweepDeg * Math.PI / 180.0;
                double cx = cutEnd.X + radius;
                double cy = cutEnd.Y;
                var end = new Point3(cx + radius * Math.Cos(Math.PI + sweepRad),
                    cy + radius * Math.Sin(Math.PI + sweepRad), topZ);
                motions.Add(NxMotion(MotionType.Helix, MotionRole.Exit, cutEnd, end, null,
                    layerIndex, pathIndex, curve.Id, ref sequence,
                    new ArcSpec
                    {
                        // NX 的 UF_PATH_helical_motion 约定：arc_center 是“螺旋终点处的中心”，
                        // 出口螺旋终点在 topZ，所以圆心 Z 必须是 topZ（不是切削层 z）。
                        Center = new Point3(cx, cy, topZ),
                        Radius = radius,
                        Clockwise = false,
                        SweepDeg = sweepDeg,
                        Pitch = pitch,
                        Tolerance = 0.01
                    }));
                var safe = new Point3(end.X, end.Y, safeZ);
                if (Math.Abs(end.Z - safeZ) > 1e-9)
                {
                    motions.Add(NxMotion(MotionType.Rapid, MotionRole.Retract, end, safe, null,
                        layerIndex, pathIndex, curve.Id, ref sequence));
                }
                return safe;
            }

            // RampOnShape 退刀：沿原曲线点列从 cutEnd 逆向上升
            if (topZ - z <= 1e-9)
            {
                motions.Add(NxMotion(MotionType.Rapid, MotionRole.Retract, cutEnd, safeEnd, null,
                    layerIndex, pathIndex, curve.Id, ref sequence));
                return safeEnd;
            }
            {
                double totalLen = PolylineLength(curve.Points);
                double angleRad = eng.RampAngleDeg * Math.PI / 180.0;
                double needL = (topZ - z) / Math.Tan(angleRad);
                double L = needL;
                double topZ2 = topZ;
                if (L > totalLen)
                {
                    L = totalLen * 0.95;
                    topZ2 = z + L * Math.Tan(angleRad);
                    AddWarning(diagnostics, "TRT-W-ENTRY-001",
                        string.Format(CultureInfo.InvariantCulture,
                            "轨迹 {0}：沿形状退刀空间不足（需要水平 {1:0.###}mm，曲线长 {2:0.###}mm），退刀高度已降为 {3:0.###}mm。",
                            curve.Id, needL, totalLen, topZ2 - z), layerIndex, curve.Id);
                }
                double remaining = L;
                double hEff = topZ2 - z;
                double consumed = 0.0;
                double curX = cutEnd.X, curY = cutEnd.Y, curZ = z;
                int i = curve.Points.Count - 1;
                while (remaining > 1e-9 && i > 0)
                {
                    Point2 a = curve.Points[i];
                    Point2 b = curve.Points[i - 1];
                    double seg = GeometryMath.Distance2(a, b);
                    if (seg <= 1e-12) { i--; continue; }
                    double step = Math.Min(seg, remaining);
                    double frac = step / seg;
                    double qx = a.X + (b.X - a.X) * frac;
                    double qy = a.Y + (b.Y - a.Y) * frac;
                    consumed += step;
                    double qz = z + hEff * Math.Min(1.0, consumed / L);
                    motions.Add(NxMotion(MotionType.Linear, MotionRole.Exit,
                        new Point3(curX, curY, curZ), new Point3(qx, qy, qz), null,
                        layerIndex, pathIndex, curve.Id, ref sequence));
                    curX = qx; curY = qy; curZ = qz;
                    remaining -= step;
                    if (step < seg - 1e-9) break;
                    i--;
                }
                var safe = new Point3(curX, curY, safeZ);
                if (Math.Abs(curZ - safeZ) > 1e-9)
                {
                    motions.Add(NxMotion(MotionType.Rapid, MotionRole.Retract,
                        new Point3(curX, curY, curZ), safe, null, layerIndex, pathIndex, curve.Id, ref sequence));
                }
                return safe;
            }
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
