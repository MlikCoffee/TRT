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

            if (request.SchemaVersion != 1)
            {
                AddError(diagnostics, "TRT-E-INPUT-002",
                    string.Format(CultureInfo.InvariantCulture, "SchemaVersion 必须为 1，实际为 {0}。", request.SchemaVersion));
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
                ValidatePattern(request.Params, diagnostics);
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

            // v1 没有安全连接策略；跨层直接连接必须显式允许。
            if (layers.Count > 1 && !options.AllowDirectLinkAcrossLayers)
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

        private static void ValidatePattern(MachiningParams parameters, List<PlanDiagnostic> diagnostics)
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

            // v1 只做几何；进退刀/步距等参数接收但不生效，给 Info 说明。
            if (parameters.ClosedEntry != EntryKind.None || parameters.OpenEntry != EntryKind.None)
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

                result.Add(new ValidatedCurve { Id = id, Points = cleaned });
            }

            if (fatal)
            {
                result.Clear();
            }
            return result;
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
                if (motion.Type != MotionType.Linear)
                {
                    AddError(diagnostics, "TRT-E-VERIFY-001",
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 条运动不是 Linear。", i));
                    ok = false;
                    continue;
                }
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
                if (motion.Role == MotionRole.Cut)
                {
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
