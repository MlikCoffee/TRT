using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using TrtEngine;

namespace TrtEngineTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Run("SingleLine110", TestSingleLine110);
                Run("TwoParallel110", TestTwoParallel110);
                Run("TwoLayers", TestTwoLayers);
                Run("IncrementalLayers", TestIncrementalLayers);
                Run("LayerOrderPreserved", TestLayerOrderPreserved);
                Run("ReverseCurve", TestReverseCurve);
                Run("DuplicatesAndBadCurves", TestDuplicatesAndBadCurves);
                Run("AllBadCurves", TestAllBadCurves);
                Run("EmptyCurves", TestEmptyCurves);
                Run("NonFinitePoint", TestNonFinitePoint);
                Run("UnsupportedPattern", TestUnsupportedPattern);
                Run("WeldingSingleLayer", TestWeldingSingleLayer);
                Run("WeldingMultiLayer", TestWeldingMultiLayer);
                Run("CrossLayerDirectDisabled", TestCrossLayerDirectDisabled);
                Run("MaxMotions", TestMaxMotions);
                Run("EmptyLayers", TestEmptyLayers);
                Run("InvalidOptions", TestInvalidOptions);
                Run("NullRequest", TestNullRequest);
                Run("InvalidTool", TestInvalidTool);
                Run("DeterminismAndCulture", TestDeterminismAndCulture);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
            }

            Console.WriteLine();
            Console.WriteLine("Tests: " + (_passed + _failed) + " total, " + _passed + " passed, " + _failed + " failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL  " + name + " — " + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // Tests
        // ------------------------------------------------------------------

        private static void TestSingleLine110()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(105, 105), P(105, -5)));
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertNear(110.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(0.0, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(110.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertEqual(1, r.Metrics.MotionCount, "motion count");
            AssertEqual(1, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(0, r.Metrics.LinkMoveCount, "link count");
            AssertEqual(1, r.Metrics.LayerCount, "layer count");
            AssertEqual(1, r.Metrics.CurveCount, "curve count");
            AssertEqual(1, r.Motions.Count, "motions");
            Motion m = r.Motions[0];
            AssertEqual(MotionType.Linear, m.Type, "type");
            AssertEqual(MotionRole.Cut, m.Role, "role");
            AssertNear(105.0, m.Start.X, 1e-9, "start.x");
            AssertNear(105.0, m.Start.Y, 1e-9, "start.y");
            AssertNear(0.0, m.Start.Z, 1e-9, "start.z");
            AssertNear(105.0, m.End.X, 1e-9, "end.x");
            AssertNear(-5.0, m.End.Y, 1e-9, "end.y");
            AssertEqual(0, m.Context.Sequence, "seq");
            AssertEqual(0, m.Context.LayerIndex, "layer");
            AssertEqual(0, m.Context.PathIndex, "path");
            AssertEqual("c0", m.Context.CurveId, "curve id");
            AssertTrue(HasCode(r, "TRT-W-SAFETY-001"), "safety warning");
            AssertTrue(HasCode(r, "TRT-I-ENTRY-001"), "entry info");
            AssertNear(105.0, r.Metrics.MinX, 1e-9, "minX");
            AssertNear(105.0, r.Metrics.MaxX, 1e-9, "maxX");
            AssertNear(-5.0, r.Metrics.MinY, 1e-9, "minY");
            AssertNear(105.0, r.Metrics.MaxY, 1e-9, "maxY");
        }

        private static void TestTwoParallel110()
        {
            PlanRequest request = BaseRequest(
                Curve("c0", P(105, 105), P(105, -5)),
                Curve("c1", P(-5, 105), P(-5, -5)));
            PlanResult r = new TrtPlanner().Plan(request);

            double link = Math.Sqrt(110.0 * 110.0 + 110.0 * 110.0);
            AssertTrue(r.Success, "expected success");
            AssertNear(220.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(link, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(220.0 + link, r.Metrics.TotalLength, 1e-9, "total");
            AssertEqual(3, r.Metrics.MotionCount, "motion count");
            AssertEqual(2, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(1, r.Metrics.LinkMoveCount, "link count");
            AssertEqual(3, r.Motions.Count, "motions");
            AssertEqual(MotionRole.Cut, r.Motions[0].Role, "m0 role");
            AssertEqual(MotionRole.Link, r.Motions[1].Role, "m1 role");
            AssertEqual(MotionRole.Cut, r.Motions[2].Role, "m2 role");
            Motion linkMotion = r.Motions[1];
            AssertNear(105.0, linkMotion.Start.X, 1e-9, "link.start.x");
            AssertNear(-5.0, linkMotion.Start.Y, 1e-9, "link.start.y");
            AssertNear(-5.0, linkMotion.End.X, 1e-9, "link.end.x");
            AssertNear(105.0, linkMotion.End.Y, 1e-9, "link.end.y");
            AssertEqual(-1, linkMotion.Context.PathIndex, "link path");
            AssertEqual(1, linkMotion.Context.Sequence, "link seq");
            AssertEqual("c1", r.Motions[2].Context.CurveId, "c1 id");
            AssertNear(375.56349186104046, r.Metrics.TotalLength, 1e-9, "prototype 375.5635");
            AssertTrue(HasCode(r, "TRT-W-SAFETY-001"), "safety warning");
        }

        private static void TestTwoLayers()
        {
            PlanRequest request = BaseRequest(
                Curve("c0", P(105, 105), P(105, -5)),
                Curve("c1", P(-5, 105), P(-5, -5)));
            request.Layers = Abs(0, -2);
            PlanResult r = new TrtPlanner().Plan(request);

            double linkSame = Math.Sqrt(110.0 * 110.0 + 110.0 * 110.0);
            double linkAcross = Math.Sqrt(110.0 * 110.0 + 110.0 * 110.0 + 2.0 * 2.0);
            double expectedCut = 440.0;
            double expectedLink = 2.0 * linkSame + linkAcross;
            AssertTrue(r.Success, "expected success");
            AssertNear(expectedCut, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(expectedLink, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(906.703332, r.Metrics.TotalLength, 1e-6, "two-layer total");
            AssertEqual(7, r.Metrics.MotionCount, "motion count");
            AssertEqual(4, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(3, r.Metrics.LinkMoveCount, "link count");
            AssertEqual(7, r.Motions.Count, "motions");
            AssertEqual(MotionRole.Link, r.Motions[3].Role, "cross-layer link role");
            Motion cross = r.Motions[3];
            AssertNear(-5.0, cross.Start.X, 1e-9, "cross.start.x");
            AssertNear(-5.0, cross.Start.Y, 1e-9, "cross.start.y");
            AssertNear(0.0, cross.Start.Z, 1e-9, "cross.start.z");
            AssertNear(105.0, cross.End.X, 1e-9, "cross.end.x");
            AssertNear(105.0, cross.End.Y, 1e-9, "cross.end.y");
            AssertNear(-2.0, cross.End.Z, 1e-9, "cross.end.z");
            AssertEqual(1, cross.Context.LayerIndex, "cross layer");
            AssertEqual(-1, cross.Context.PathIndex, "cross path");
            AssertNear(0.0, r.Motions[0].Start.Z, 1e-9, "layer0 z");
            AssertNear(-2.0, r.Motions[4].Start.Z, 1e-9, "layer1 z");
            AssertNear(-2.0, r.Metrics.MinZ, 1e-9, "minZ");
            AssertNear(0.0, r.Metrics.MaxZ, 1e-9, "maxZ");
            AssertContinuity(r);
        }

        private static void TestIncrementalLayers()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(0, 35)));
            request.Layers = new LayerSpec { Mode = LayerMode.Incremental, Z0 = 1.0, ZStep = 2.0, ZCount = 3 };
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertEqual(5, r.Motions.Count, "motions");
            AssertEqual(3, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(2, r.Metrics.LinkMoveCount, "link count");
            AssertNear(1.0, r.Motions[0].Start.Z, 1e-9, "z0");
            AssertNear(3.0, r.Motions[2].Start.Z, 1e-9, "z1");
            AssertNear(5.0, r.Motions[4].Start.Z, 1e-9, "z2");
            AssertNear(1.0, r.Metrics.MinZ, 1e-9, "minZ");
            AssertNear(5.0, r.Metrics.MaxZ, 1e-9, "maxZ");
        }

        private static void TestLayerOrderPreserved()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Layers = Abs(5, 0);
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertEqual(3, r.Motions.Count, "motions");
            AssertNear(5.0, r.Motions[0].Start.Z, 1e-9, "first layer z");
            AssertNear(0.0, r.Motions[2].Start.Z, 1e-9, "second layer z");
            AssertNear(5.0, r.Metrics.MaxZ, 1e-9, "maxZ");
            AssertNear(0.0, r.Metrics.MinZ, 1e-9, "minZ");
        }

        private static void TestReverseCurve()
        {
            TrajectoryCurve curve = Curve("c0", P(0, 0), P(50, 0), P(50, 30));
            curve.Reverse = true;
            PlanResult r = new TrtPlanner().Plan(BaseRequest(curve));

            AssertTrue(r.Success, "expected success");
            AssertNear(80.0, r.Metrics.CutLength, 1e-9, "length");
            AssertEqual(2, r.Motions.Count, "motions");
            AssertNear(50.0, r.Motions[0].Start.X, 1e-9, "first start.x");
            AssertNear(30.0, r.Motions[0].Start.Y, 1e-9, "first start.y");
            AssertNear(50.0, r.Motions[0].End.X, 1e-9, "first end.x");
            AssertNear(0.0, r.Motions[0].End.Y, 1e-9, "first end.y");
            AssertNear(0.0, r.Motions[1].End.X, 1e-9, "last end.x");
            AssertNear(0.0, r.Motions[1].End.Y, 1e-9, "last end.y");
        }

        private static void TestDuplicatesAndBadCurves()
        {
            PlanRequest request = BaseRequest(
                Curve("dup", P(0, 0), P(0, 0), P(10, 0)),
                Curve("short", P(5, 5)));
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertEqual(1, r.Metrics.CurveCount, "curve count");
            AssertEqual(1, r.Metrics.MotionCount, "motion count");
            AssertNear(10.0, r.Metrics.TotalLength, 1e-9, "length");
            AssertTrue(HasCode(r, "TRT-W-GEOM-001"), "duplicate warning");
            AssertTrue(HasCode(r, "TRT-W-GEOM-002"), "short warning");
            AssertEqual(1, r.Motions.Count, "motions");
            AssertEqual("dup", r.Motions[0].Context.CurveId, "curve id");
        }

        private static void TestAllBadCurves()
        {
            PlanRequest request = BaseRequest(Curve("short", P(5, 5)));
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-GEOM-002"), "error code");
            AssertTrue(HasCode(r, "TRT-W-GEOM-002"), "short warning");
        }

        private static void TestEmptyCurves()
        {
            PlanRequest request = BaseRequest();
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-INPUT-004"), "error code");
        }

        private static void TestNonFinitePoint()
        {
            PlanRequest request = BaseRequest(Curve("bad", P(0, 0), P(double.NaN, 5)));
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-GEOM-001"), "error code");
        }

        private static void TestUnsupportedPattern()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Params.Pattern = PatternKind.ZigZag;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-PATTERN-001"), "error code");
        }

        private static void TestWeldingSingleLayer()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Process = ProcessKind.Welding;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertEqual(1, r.Metrics.LayerCount, "layers");
            AssertNear(10.0, r.Metrics.TotalLength, 1e-9, "length");
        }

        private static void TestWeldingMultiLayer()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Process = ProcessKind.Welding;
            request.Layers = Abs(0, -2);
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-WELD-001"), "error code");
        }

        private static void TestCrossLayerDirectDisabled()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Layers = Abs(0, -2);
            request.Options.AllowDirectLinkAcrossLayers = false;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-LINK-001"), "error code");
        }

        private static void TestMaxMotions()
        {
            PlanRequest request = BaseRequest(
                Curve("c0", P(0, 0), P(10, 0)),
                Curve("c1", P(0, 10), P(10, 10)));
            request.Options.MaxMotions = 1;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-LIMIT-001"), "error code");
        }

        private static void TestEmptyLayers()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Layers = new LayerSpec { Mode = LayerMode.Absolute, ZValues = new double[0] };
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-LAYER-001"), "error code");
        }

        private static void TestInvalidOptions()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Options.DuplicateToleranceMm = -1.0;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-OPTIONS-001"), "error code");
        }

        private static void TestNullRequest()
        {
            PlanResult r = new TrtPlanner().Plan(null);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-INPUT-001"), "error code");
        }

        private static void TestInvalidTool()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Tool.Diameter = double.NaN;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertFalse(r.Success, "expected failure");
            AssertEqual(0, r.Motions.Count, "motions");
            AssertTrue(HasCode(r, "TRT-E-TOOL-001"), "error code");
        }

        private static void TestDeterminismAndCulture()
        {
            PlanRequest request = BaseRequest(
                Curve("c0", P(105, 105), P(105, -5)),
                Curve("c1", P(-5, 105), P(-5, -5)));
            request.Layers = Abs(0, -2);

            PlanResult a = new TrtPlanner().Plan(request);
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            PlanResult b = new TrtPlanner().Plan(request);
            Thread.CurrentThread.CurrentCulture = new CultureInfo("en-US");

            AssertTrue(a.Success && b.Success, "both succeed");
            AssertEqual(a.Motions.Count, b.Motions.Count, "motion count");
            AssertEqual(a.Metrics.MotionCount, b.Metrics.MotionCount, "metrics count");
            AssertNear(a.Metrics.CutLength, b.Metrics.CutLength, 1e-12, "cut metrics");
            AssertNear(a.Metrics.LinkLength, b.Metrics.LinkLength, 1e-12, "link metrics");
            AssertNear(a.Metrics.TotalLength, b.Metrics.TotalLength, 1e-12, "total metrics");
            for (int i = 0; i < a.Motions.Count; i++)
            {
                Motion x = a.Motions[i];
                Motion y = b.Motions[i];
                AssertEqual(x.Type, y.Type, "type " + i);
                AssertEqual(x.Role, y.Role, "role " + i);
                AssertEqual(x.Start.X, y.Start.X, "sx " + i);
                AssertEqual(x.Start.Y, y.Start.Y, "sy " + i);
                AssertEqual(x.Start.Z, y.Start.Z, "sz " + i);
                AssertEqual(x.End.X, y.End.X, "ex " + i);
                AssertEqual(x.End.Y, y.End.Y, "ey " + i);
                AssertEqual(x.End.Z, y.End.Z, "ez " + i);
                AssertEqual(x.Context.Sequence, y.Context.Sequence, "seq " + i);
                AssertEqual(x.Context.LayerIndex, y.Context.LayerIndex, "layer " + i);
                AssertEqual(x.Context.PathIndex, y.Context.PathIndex, "path " + i);
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static PlanRequest BaseRequest(params TrajectoryCurve[] curves)
        {
            return new PlanRequest
            {
                Process = ProcessKind.Mill,
                Tool = new ToolSpec { Kind = ToolKind.EndMill, Diameter = 12.0, Name = "D12" },
                Curves = curves,
                Layers = Abs(0.0),
                Params = new MachiningParams(),
                Options = new PlanOptions()
            };
        }

        private static LayerSpec Abs(params double[] zValues)
        {
            return new LayerSpec { Mode = LayerMode.Absolute, ZValues = zValues };
        }

        private static TrajectoryCurve Curve(string id, params Point2[] points)
        {
            return new TrajectoryCurve { Id = id, Points = points };
        }

        private static Point2 P(double x, double y)
        {
            return new Point2(x, y);
        }

        private static bool HasCode(PlanResult result, string code)
        {
            return result.Diagnostics.Any(d => d.Code == code);
        }

        private static void AssertContinuity(PlanResult result)
        {
            for (int i = 1; i < result.Motions.Count; i++)
            {
                Motion prev = result.Motions[i - 1];
                Motion cur = result.Motions[i];
                double dx = cur.Start.X - prev.End.X;
                double dy = cur.Start.Y - prev.End.Y;
                double dz = cur.Start.Z - prev.End.Z;
                double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                AssertTrue(d <= 1e-6, "motion continuity at " + i + ": " + d);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        private static void AssertFalse(bool condition, string message)
        {
            if (condition)
            {
                throw new Exception(message);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception(message + ": expected=" + expected + ", actual=" + actual);
            }
        }

        private static void AssertNear(double expected, double actual, double tolerance, string message)
        {
            if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
            {
                throw new Exception(message + ": expected=" + expected.ToString("R", CultureInfo.InvariantCulture)
                    + ", actual=" + actual.ToString("R", CultureInfo.InvariantCulture)
                    + ", tol=" + tolerance.ToString("R", CultureInfo.InvariantCulture));
            }
        }
    }
}
