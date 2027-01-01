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
                Run("SafeSingleOpenArc", TestSafeSingleOpenArc);
                Run("SafeTwoCurvesLinear", TestSafeTwoCurvesLinear);
                Run("SafeTwoLayersPlunge", TestSafeTwoLayersPlunge);
                Run("SafeClosedPlunge", TestSafeClosedPlunge);
                Run("SafeClosedHelix", TestSafeClosedHelix);
                Run("SafeClosedRamp", TestSafeClosedRamp);
                Run("SafeInvalidEntryParams", TestSafeInvalidEntryParams);
                Run("NxOpenArcDefaults", TestNxOpenArcDefaults);
                Run("NxOpenLinearRetractLinear", TestNxOpenLinearRetractLinear);
                Run("NxOpenArcCustomMm", TestNxOpenArcCustomMm);
                Run("NxClosedHelixExit", TestNxClosedHelixExit);
                Run("NxHeightFrom", TestNxHeightFrom);
                Run("NxClosedRampOnShape", TestNxClosedRampOnShape);
                Run("NxClosedPlungeLift", TestNxClosedPlungeLift);
                Run("NxNoneEngage", TestNxNoneEngage);
                Run("NxSameAsOpen", TestNxSameAsOpen);
                Run("NxFinalRetractLift", TestNxFinalRetractLift);
                Run("NxInvalidParams", TestNxInvalidParams);
                Run("RadialZeroUnchanged", TestRadialZeroUnchanged);
                Run("RadialOpenLine", TestRadialOpenLine);
                Run("RadialDirectionRight", TestRadialDirectionRight);
                Run("RadialClosedRing", TestRadialClosedRing);
                Run("RadialInvalid", TestRadialInvalid);
                Run("RadialNxV3", TestRadialNxV3);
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
        // v1.5 safe moves / entry-exit (SchemaVersion = 2)
        // ------------------------------------------------------------------

        private static void TestSafeSingleOpenArc()
        {
            PlanRequest request = SafeRequest(Curve("c0", P(105, 105), P(105, -5)));
            PlanResult r = new TrtPlanner().Plan(request);

            double arcLength = Math.PI * 5.0 / 2.0;
            AssertTrue(r.Success, "expected success");
            AssertEqual(4, r.Motions.Count, "motions");
            AssertEqual(1, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(2, r.Metrics.LinkMoveCount, "link count");
            AssertEqual(1, r.Metrics.RapidMoveCount, "rapid count");
            AssertNear(110.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(10.0 + arcLength, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(10.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(130.0 + arcLength, r.Metrics.TotalLength, 1e-9, "total");

            Motion plunge = r.Motions[0];
            AssertEqual(MotionType.Linear, plunge.Type, "plunge type");
            AssertEqual(MotionRole.Plunge, plunge.Role, "plunge role");
            AssertNear(110.0, plunge.Start.X, 1e-9, "plunge start x");
            AssertNear(110.0, plunge.Start.Y, 1e-9, "plunge start y");
            AssertNear(10.0, plunge.Start.Z, 1e-9, "plunge start z");
            AssertNear(0.0, plunge.End.Z, 1e-9, "plunge end z");

            Motion arc = r.Motions[1];
            AssertEqual(MotionType.Arc, arc.Type, "arc type");
            AssertEqual(MotionRole.Entry, arc.Role, "arc role");
            AssertEqual(false, arc.Arc.Clockwise, "arc direction");
            AssertNear(5.0, arc.Arc.Radius, 1e-9, "arc radius");
            AssertNear(90.0, arc.Arc.SweepDeg, 1e-9, "arc sweep");
            AssertNear(110.0, arc.Arc.Center.X, 1e-9, "arc center x");
            AssertNear(105.0, arc.Arc.Center.Y, 1e-9, "arc center y");
            AssertNear(105.0, arc.End.X, 1e-9, "arc end x");
            AssertNear(105.0, arc.End.Y, 1e-9, "arc end y");

            AssertEqual(MotionRole.Cut, r.Motions[2].Role, "cut role");
            AssertEqual(MotionType.Rapid, r.Motions[3].Type, "retract type");
            AssertEqual(MotionRole.Retract, r.Motions[3].Role, "retract role");
            AssertNear(10.0, r.Motions[3].End.Z, 1e-9, "retract end z");
            AssertContinuity(r);
            AssertTrue(HasCode(r, "TRT-W-SAFETY-002"), "safe warning");
            AssertFalse(HasCode(r, "TRT-W-SAFETY-001"), "v1 warning not present");
        }

        private static void TestSafeTwoCurvesLinear()
        {
            PlanRequest request = SafeRequest(
                Curve("c0", P(105, 105), P(105, -5)),
                Curve("c1", P(-5, 105), P(-5, -5)));
            request.Params.OpenEntry = EntryKind.Linear;
            request.Params.PlungeFeed = 100.0;
            request.Params.LeadFeed = 300.0;
            request.Params.CutFeed = 500.0;
            PlanResult r = new TrtPlanner().Plan(request);

            double rapidLink = Math.Sqrt(110.0 * 110.0 + 115.0 * 115.0);
            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(9, r.Motions.Count, "motions");
            AssertEqual(2, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(4, r.Metrics.LinkMoveCount, "link count");
            AssertEqual(3, r.Metrics.RapidMoveCount, "rapid count");
            AssertNear(220.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(30.0, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(20.0 + rapidLink, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(250.0 + 20.0 + rapidLink, r.Metrics.TotalLength, 1e-9, "total");

            AssertEqual(MotionRole.Plunge, r.Motions[0].Role, "c0 plunge");
            AssertEqual(MotionRole.Entry, r.Motions[1].Role, "c0 entry");
            AssertEqual(MotionRole.Cut, r.Motions[2].Role, "c0 cut");
            AssertEqual(MotionRole.Retract, r.Motions[3].Role, "c0 retract");
            AssertNear(100.0, (double)r.Motions[0].Feed, 1e-9, "plunge feed");
            AssertNear(300.0, (double)r.Motions[1].Feed, 1e-9, "lead feed");
            AssertNear(500.0, (double)r.Motions[2].Feed, 1e-9, "cut feed");
            AssertFalse(r.Motions[3].Feed.HasValue, "retract feed null");

            Motion link = r.Motions[4];
            AssertEqual(MotionType.Rapid, link.Type, "link type");
            AssertEqual(MotionRole.Link, link.Role, "link role");
            AssertNear(10.0, link.Start.Z, 1e-9, "link start z");
            AssertNear(10.0, link.End.Z, 1e-9, "link end z");
            AssertNear(-5.0, link.End.X, 1e-9, "link end x");
            AssertNear(110.0, link.End.Y, 1e-9, "link end y");
            AssertNear(rapidLink, Math.Sqrt(
                Math.Pow(link.End.X - link.Start.X, 2) + Math.Pow(link.End.Y - link.Start.Y, 2)), 1e-9, "link length");

            AssertEqual(MotionRole.Cut, r.Motions[7].Role, "c1 cut");
            AssertEqual(MotionRole.Retract, r.Motions[8].Role, "c1 retract");
            AssertContinuity(r);
        }

        private static void TestSafeTwoLayersPlunge()
        {
            PlanRequest request = SafeRequest(Curve("c0", P(105, 105), P(105, -5)));
            request.Layers = Abs(0, -2);
            request.Params.OpenEntry = EntryKind.Plunge;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(7, r.Motions.Count, "motions");
            AssertEqual(2, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(2, r.Metrics.LinkMoveCount, "link count");
            AssertEqual(3, r.Metrics.RapidMoveCount, "rapid count");
            AssertNear(220.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(22.0, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(132.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(374.0, r.Metrics.TotalLength, 1e-9, "total");

            AssertEqual(MotionRole.Retract, r.Motions[2].Role, "layer0 retract");
            AssertNear(10.0, r.Motions[2].End.Z, 1e-9, "safe z");
            AssertEqual(MotionType.Rapid, r.Motions[3].Type, "layer link type");
            AssertEqual(MotionRole.Link, r.Motions[3].Role, "layer link role");
            AssertNear(10.0, r.Motions[3].Start.Z, 1e-9, "layer link start z");
            AssertNear(10.0, r.Motions[3].End.Z, 1e-9, "layer link end z");
            AssertEqual(MotionRole.Plunge, r.Motions[4].Role, "layer1 plunge");
            AssertNear(12.0, Math.Abs(r.Motions[4].End.Z - r.Motions[4].Start.Z), 1e-9, "layer1 plunge length");
            AssertEqual(MotionRole.Retract, r.Motions[6].Role, "layer1 retract");
            AssertNear(10.0, r.Motions[6].End.Z, 1e-9, "final safe z");
            AssertContinuity(r);
        }

        private static void TestSafeClosedPlunge()
        {
            PlanRequest request = SafeRequest(ClosedCurve());
            request.Params.ClosedEntry = EntryKind.Plunge;
            PlanResult r = new TrtPlanner().Plan(request);

            double cut = 10.0 + 10.0 + Math.Sqrt(200.0);
            AssertTrue(r.Success, "expected success");
            AssertEqual(5, r.Motions.Count, "motions");
            AssertEqual(MotionRole.Plunge, r.Motions[0].Role, "entry plunge");
            AssertEqual(3, r.Metrics.CutMoveCount, "cut count");
            AssertEqual(1, r.Metrics.LinkMoveCount, "link count");
            AssertEqual(1, r.Metrics.RapidMoveCount, "rapid count");
            AssertNear(cut, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(10.0, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(10.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(cut + 20.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
        }

        private static void TestSafeClosedHelix()
        {
            PlanRequest request = SafeRequest(ClosedCurve());
            request.Params.ClosedEntry = EntryKind.Helix;
            PlanResult r = new TrtPlanner().Plan(request);

            double cut = 10.0 + 10.0 + Math.Sqrt(200.0);
            double helix = Math.Sqrt(Math.Pow(2.0 * Math.PI * 5.0 * 2.0, 2) + 10.0 * 10.0);
            AssertTrue(r.Success, "expected success");
            AssertEqual(5, r.Motions.Count, "motions");
            Motion entry = r.Motions[0];
            AssertEqual(MotionType.Helix, entry.Type, "helix type");
            AssertEqual(MotionRole.Entry, entry.Role, "helix role");
            AssertNear(0.0, entry.Start.X, 1e-9, "helix start x");
            AssertNear(0.0, entry.Start.Y, 1e-9, "helix start y");
            AssertNear(10.0, entry.Start.Z, 1e-9, "helix start z");
            AssertNear(0.0, entry.End.Z, 1e-9, "helix end z");
            AssertEqual(false, entry.Arc.Clockwise, "helix direction");
            AssertNear(5.0, entry.Arc.Radius, 1e-9, "helix radius");
            AssertNear(5.0, entry.Arc.Center.X, 1e-9, "helix center x");
            AssertNear(0.0, entry.Arc.Center.Y, 1e-9, "helix center y");
            AssertNear(720.0, entry.Arc.SweepDeg, 1e-9, "helix sweep");
            AssertNear(-5.0, entry.Arc.Pitch, 1e-9, "helix pitch");
            AssertNear(helix, r.Metrics.LinkLength, 1e-9, "helix length");
            AssertNear(cut, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(10.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(helix + cut + 10.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
        }

        private static void TestSafeClosedRamp()
        {
            PlanRequest request = SafeRequest(ClosedCurve());
            request.Params.ClosedEntry = EntryKind.Ramp;
            PlanResult r = new TrtPlanner().Plan(request);

            double cut = 10.0 + 10.0 + Math.Sqrt(200.0);
            double horizontal = 10.0 / Math.Tan(30.0 * Math.PI / 180.0);
            double ramp = Math.Sqrt(horizontal * horizontal + 100.0);
            AssertTrue(r.Success, "expected success");
            AssertEqual(5, r.Motions.Count, "motions");
            Motion entry = r.Motions[0];
            AssertEqual(MotionType.Linear, entry.Type, "ramp type");
            AssertEqual(MotionRole.Entry, entry.Role, "ramp role");
            AssertNear(-horizontal, entry.Start.X, 1e-9, "ramp start x");
            AssertNear(0.0, entry.Start.Y, 1e-9, "ramp start y");
            AssertNear(10.0, entry.Start.Z, 1e-9, "ramp start z");
            AssertNear(0.0, entry.End.X, 1e-9, "ramp end x");
            AssertNear(0.0, entry.End.Y, 1e-9, "ramp end y");
            AssertNear(0.0, entry.End.Z, 1e-9, "ramp end z");
            AssertNear(ramp, r.Metrics.LinkLength, 1e-9, "ramp length");
            AssertNear(cut + ramp + 10.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
        }

        private static void TestSafeInvalidEntryParams()
        {
            PlanRequest openHelix = SafeRequest(Curve("c0", P(0, 0), P(10, 0)));
            openHelix.Params.OpenEntry = EntryKind.Helix;
            PlanResult r1 = new TrtPlanner().Plan(openHelix);
            AssertFalse(r1.Success, "open helix should fail");
            AssertEqual(0, r1.Motions.Count, "open helix motions");
            AssertTrue(HasCode(r1, "TRT-E-ENTRY-001"), "open helix code");

            PlanRequest closedArc = SafeRequest(ClosedCurve());
            closedArc.Params.ClosedEntry = EntryKind.Arc;
            PlanResult r2 = new TrtPlanner().Plan(closedArc);
            AssertFalse(r2.Success, "closed arc should fail");
            AssertTrue(HasCode(r2, "TRT-E-ENTRY-001"), "closed arc code");

            PlanRequest zeroSafe = SafeRequest(Curve("c0", P(0, 0), P(10, 0)));
            zeroSafe.Params.SafeClearance = 0.0;
            PlanResult r3 = new TrtPlanner().Plan(zeroSafe);
            AssertFalse(r3.Success, "zero safe clearance should fail");
            AssertTrue(HasCode(r3, "TRT-E-SAFE-001"), "safe clearance code");

            PlanRequest zeroHelix = SafeRequest(ClosedCurve());
            zeroHelix.Params.ClosedEntry = EntryKind.Helix;
            zeroHelix.Params.HelixRadius = 0.0;
            PlanResult r4 = new TrtPlanner().Plan(zeroHelix);
            AssertFalse(r4.Success, "zero helix radius should fail");
            AssertTrue(HasCode(r4, "TRT-E-ENTRY-001"), "helix radius code");
        }

        // ------------------------------------------------------------------
        // v3 NX 风格进退刀（SchemaVersion = 3）
        // ------------------------------------------------------------------

        private static void TestNxOpenArcDefaults()
        {
            PlanRequest request = NxRequest(Curve("c0", P(105, 105), P(105, -5)));
            PlanResult r = new TrtPlanner().Plan(request);

            double arc = 6.0 * Math.PI / 2.0;
            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(6, r.Motions.Count, "motions");
            AssertEqual(MotionType.Rapid, r.Motions[0].Type, "pos rapid type");
            AssertEqual(MotionRole.Link, r.Motions[0].Role, "pos rapid role");
            AssertNear(10.0, r.Motions[0].Start.Z, 1e-9, "pos start z");
            AssertNear(3.0, r.Motions[0].End.Z, 1e-9, "pos end z");
            AssertEqual(MotionRole.Plunge, r.Motions[1].Role, "plunge role");
            AssertNear(3.0, r.Motions[1].Start.Z, 1e-9, "plunge start z");
            AssertEqual(MotionType.Arc, r.Motions[2].Type, "entry arc type");
            AssertEqual(MotionRole.Entry, r.Motions[2].Role, "entry role");
            AssertNear(111.0, r.Motions[2].Start.X, 1e-9, "arc start x");
            AssertNear(111.0, r.Motions[2].Start.Y, 1e-9, "arc start y");
            AssertNear(6.0, r.Motions[2].Arc.Radius, 1e-9, "arc radius");
            AssertNear(90.0, r.Motions[2].Arc.SweepDeg, 1e-9, "arc sweep");
            AssertEqual(MotionRole.Cut, r.Motions[3].Role, "cut role");
            AssertEqual(MotionType.Arc, r.Motions[4].Type, "exit arc type");
            AssertEqual(MotionRole.Exit, r.Motions[4].Role, "exit role");
            AssertNear(111.0, r.Motions[4].End.X, 1e-9, "exit end x");
            AssertNear(-11.0, r.Motions[4].End.Y, 1e-9, "exit end y");
            AssertEqual(MotionRole.Retract, r.Motions[5].Role, "retract role");
            AssertEqual(MotionType.Rapid, r.Motions[5].Type, "retract type");
            AssertNear(110.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(3.0 + 2.0 * arc, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(17.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(110.0 + 3.0 + 2.0 * arc + 17.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
            AssertTrue(HasCode(r, "TRT-W-SAFETY-002"), "safety warning");
        }

        private static void TestNxOpenLinearRetractLinear()
        {
            PlanRequest request = NxRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Params.Engage.Open = EngageKind.Linear;
            request.Params.Retract.Type = RetractKind.Linear;
            request.Params.Retract.Length = 4.0;
            request.Params.Retract.LengthUnit = ValueUnit.Millimeter;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(6, r.Motions.Count, "motions");
            AssertEqual(MotionType.Rapid, r.Motions[0].Type, "pos rapid");
            AssertEqual(MotionRole.Plunge, r.Motions[1].Role, "plunge role");
            AssertNear(3.0, r.Motions[1].Start.Z, 1e-9, "plunge start z");
            AssertEqual(MotionType.Linear, r.Motions[2].Type, "entry type");
            AssertEqual(MotionRole.Entry, r.Motions[2].Role, "entry role");
            AssertNear(-5.0, r.Motions[2].Start.X, 1e-9, "entry start x");
            AssertNear(0.0, r.Motions[2].Start.Z, 1e-9, "entry start z");
            AssertEqual(MotionRole.Cut, r.Motions[3].Role, "cut");
            AssertEqual(MotionType.Linear, r.Motions[4].Type, "exit type");
            AssertEqual(MotionRole.Exit, r.Motions[4].Role, "exit role");
            AssertNear(10.0, r.Motions[4].Start.X, 1e-9, "exit start x");
            AssertNear(14.0, r.Motions[4].End.X, 1e-9, "exit end x");
            AssertEqual(MotionType.Rapid, r.Motions[5].Type, "retract type");
            AssertEqual(MotionRole.Retract, r.Motions[5].Role, "retract role");
            AssertNear(10.0, r.Motions[5].End.Z, 1e-9, "retract end z");
            AssertNear(10.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(12.0, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(17.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(39.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);

            PlanRequest rel = NxRequest(Curve("c0", P(0, 0), P(10, 0)));
            rel.Params.Engage.Open = EngageKind.LinearRelativeToCut;
            rel.Params.Retract.Type = RetractKind.Linear;
            rel.Params.Retract.Length = 4.0;
            rel.Params.Retract.LengthUnit = ValueUnit.Millimeter;
            PlanResult r2 = new TrtPlanner().Plan(rel);
            AssertTrue(r2.Success, "relative expected success: " + DiagText(r2));
            AssertNear(r.Metrics.TotalLength, r2.Metrics.TotalLength, 1e-9, "relative same geometry");
        }

        private static void TestNxOpenArcCustomMm()
        {
            PlanRequest request = NxRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Params.Engage.Open = EngageKind.Arc;
            request.Params.Engage.ArcRadius = 5.0;
            request.Params.Engage.ArcRadiusUnit = ValueUnit.Millimeter;
            request.Params.Engage.ArcAngleDeg = 60.0;
            request.Params.Engage.Height = 2.0;
            PlanResult r = new TrtPlanner().Plan(request);

            double arc = 5.0 * Math.PI / 3.0;
            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(6, r.Motions.Count, "motions");
            AssertNear(2.0, r.Motions[0].End.Z, 1e-9, "pos end z");
            AssertEqual(MotionRole.Plunge, r.Motions[1].Role, "plunge");
            AssertNear(2.0, r.Motions[1].Start.Z, 1e-9, "plunge start z");
            AssertEqual(MotionType.Arc, r.Motions[2].Type, "entry arc");
            AssertNear(-4.330127018922193, r.Motions[2].Start.X, 1e-9, "arc start x");
            AssertNear(2.5, r.Motions[2].Start.Y, 1e-9, "arc start y");
            AssertNear(60.0, r.Motions[2].Arc.SweepDeg, 1e-9, "arc sweep");
            AssertNear(5.0, r.Motions[2].Arc.Radius, 1e-9, "arc radius");
            AssertEqual(MotionRole.Exit, r.Motions[4].Role, "exit arc");
            AssertNear(14.330127018922193, r.Motions[4].End.X, 1e-9, "exit end x");
            AssertNear(2.5, r.Motions[4].End.Y, 1e-9, "exit end y");
            AssertNear(10.0 + 2.0 + 2.0 * arc + 18.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertNear(10.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(2.0 + 2.0 * arc, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(18.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertContinuity(r);
        }

        private static void TestNxClosedHelixExit()
        {
            PlanRequest request = NxRequest(SquareCurve());
            PlanResult r = new TrtPlanner().Plan(request);

            double angle = 15.0 * Math.PI / 180.0;
            double helix = 3.0 / Math.Sin(angle);
            double pitch = Math.PI * 10.8 * Math.Tan(angle);
            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(8, r.Motions.Count, "motions");
            AssertEqual(MotionType.Rapid, r.Motions[0].Type, "pos rapid");
            AssertNear(3.0, r.Motions[0].End.Z, 1e-9, "pos end z");
            AssertEqual(MotionType.Helix, r.Motions[1].Type, "entry helix");
            AssertEqual(MotionRole.Entry, r.Motions[1].Role, "entry role");
            AssertNear(5.4, r.Motions[1].Arc.Radius, 1e-9, "helix radius");
            AssertNear(-pitch, r.Motions[1].Arc.Pitch, 1e-9, "entry pitch");
            AssertNear(helmSweep(pitch, helix), r.Motions[1].Arc.SweepDeg, 1e-9, "entry sweep");
            AssertEqual(MotionRole.Cut, r.Motions[2].Role, "cut");
            AssertEqual(MotionType.Helix, r.Motions[6].Type, "exit helix");
            AssertEqual(MotionRole.Exit, r.Motions[6].Role, "exit role");
            AssertNear(5.4, r.Motions[6].Arc.Radius, 1e-9, "exit radius");
            AssertNear(pitch, r.Motions[6].Arc.Pitch, 1e-9, "exit pitch");
            AssertNear(r.Motions[1].Arc.SweepDeg, r.Motions[6].Arc.SweepDeg, 1e-9, "exit sweep");
            AssertEqual(MotionRole.Retract, r.Motions[7].Role, "retract");
            AssertEqual(MotionType.Rapid, r.Motions[7].Type, "retract type");
            AssertNear(10.0, r.Motions[7].End.Z, 1e-9, "retract end z");
            AssertNear(40.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(2.0 * helix, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(14.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(40.0 + 2.0 * helix + 14.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
        }

        private static double helmSweep(double pitch, double helixLen)
        {
            // helixLen = turns * sqrt((2πR)^2 + pitch^2)
            double turns = helixLen / Math.Sqrt(Math.Pow(2.0 * Math.PI * 5.4, 2.0) + pitch * pitch);
            return turns * 360.0;
        }

        private static void TestNxHeightFrom()
        {
            PlanRequest prev = NxRequest(SquareCurve());
            prev.Layers = Abs(0.0, -5.0);
            PlanResult r = new TrtPlanner().Plan(prev);
            AssertTrue(r.Success, "prev success: " + DiagText(r));
            Motion e1 = r.Motions.First(m => m.Role == MotionRole.Entry && m.Context.LayerIndex == 1);
            AssertNear(3.0, e1.Start.Z, 1e-9, "previous layer top z");

            PlanRequest cur = NxRequest(SquareCurve());
            cur.Layers = Abs(0.0, -5.0);
            cur.Params.Engage.HeightFrom = HeightFromKind.CurrentLayer;
            PlanResult r2 = new TrtPlanner().Plan(cur);
            AssertTrue(r2.Success, "current success: " + DiagText(r2));
            Motion e2 = r2.Motions.First(m => m.Role == MotionRole.Entry && m.Context.LayerIndex == 1);
            AssertNear(-2.0, e2.Start.Z, 1e-9, "current layer top z");
        }

        private static void TestNxClosedRampOnShape()
        {
            PlanRequest request = NxRequest(SquareCurve());
            request.Params.Engage.Closed = EngageKind.RampOnShape;
            PlanResult r = new TrtPlanner().Plan(request);

            double angle = 15.0 * Math.PI / 180.0;
            double L = 3.0 / Math.Tan(angle);
            double ramp3d = Math.Sqrt(L * L + 9.0);
            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(9, r.Motions.Count, "motions");
            var entries = r.Motions.Where(m => m.Role == MotionRole.Entry).ToList();
            var exits = r.Motions.Where(m => m.Role == MotionRole.Exit).ToList();
            var cuts = r.Motions.Where(m => m.Role == MotionRole.Cut).ToList();
            AssertEqual(2, entries.Count, "entry motions");
            AssertEqual(2, exits.Count, "exit motions");
            AssertEqual(3, cuts.Count, "cut motions");
            AssertTrue(entries.All(m => m.Type == MotionType.Linear), "entry linear");
            AssertTrue(exits.All(m => m.Type == MotionType.Linear), "exit linear");
            AssertNear(3.0, entries[0].Start.Z, 1e-9, "ramp start z");
            AssertNear(10.0, entries[1].End.X, 1e-9, "ramp end x");
            AssertNear(L - 10.0, entries[1].End.Y, 1e-9, "ramp end y");
            AssertNear(0.0, entries[1].End.Z, 1e-9, "ramp end z");
            AssertNear(10.0, cuts[0].Start.X, 1e-9, "cut start x");
            AssertNear(L - 10.0, cuts[0].Start.Y, 1e-9, "cut start y");
            AssertNear(40.0 - L, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(2.0 * ramp3d, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(14.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(40.0 - L + 2.0 * ramp3d + 14.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertFalse(HasCode(r, "TRT-W-ENTRY-001"), "no space warning");
            AssertContinuity(r);
        }

        private static void TestNxClosedPlungeLift()
        {
            PlanRequest request = NxRequest(SquareCurve());
            request.Params.Engage.Closed = EngageKind.Plunge;
            request.Params.Retract.Type = RetractKind.Lift;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(7, r.Motions.Count, "motions");
            AssertEqual(MotionType.Rapid, r.Motions[0].Type, "pos rapid");
            AssertNear(3.0, r.Motions[0].End.Z, 1e-9, "pos end z");
            AssertEqual(MotionRole.Plunge, r.Motions[1].Role, "plunge");
            AssertNear(3.0, r.Motions[1].Start.Z, 1e-9, "plunge start z");
            AssertEqual(MotionRole.Cut, r.Motions[2].Role, "cut");
            AssertEqual(MotionRole.Retract, r.Motions[6].Role, "retract");
            AssertEqual(MotionType.Rapid, r.Motions[6].Type, "retract type");
            AssertNear(0.0, r.Motions[6].Start.Z, 1e-9, "retract start z");
            AssertNear(10.0, r.Motions[6].End.Z, 1e-9, "retract end z");
            AssertNear(40.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(3.0, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(17.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(60.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
        }

        private static void TestNxNoneEngage()
        {
            PlanRequest request = NxRequest(Curve("c0", P(0, 0), P(10, 0)));
            request.Params.Engage.Open = EngageKind.None;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(3, r.Motions.Count, "motions");
            AssertEqual(MotionType.Rapid, r.Motions[0].Type, "pos rapid");
            AssertEqual(MotionRole.Link, r.Motions[0].Role, "pos role");
            AssertNear(10.0, r.Motions[0].Start.Z, 1e-9, "pos start z");
            AssertNear(0.0, r.Motions[0].End.Z, 1e-9, "pos end z");
            AssertEqual(MotionRole.Cut, r.Motions[1].Role, "cut");
            AssertEqual(MotionRole.Retract, r.Motions[2].Role, "retract");
            AssertNear(10.0, r.Metrics.CutLength, 1e-9, "cut");
            AssertNear(0.0, r.Metrics.LinkLength, 1e-9, "link");
            AssertNear(20.0, r.Metrics.RapidLength, 1e-9, "rapid");
            AssertNear(30.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
        }

        private static void TestNxSameAsOpen()
        {
            PlanRequest request = NxRequest(SquareCurve());
            request.Params.Engage.Closed = EngageKind.SameAsOpen;
            PlanResult r = new TrtPlanner().Plan(request);

            double arc = 6.0 * Math.PI / 2.0;
            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(9, r.Motions.Count, "motions");
            AssertEqual(MotionType.Arc, r.Motions[2].Type, "entry arc type");
            AssertEqual(MotionRole.Entry, r.Motions[2].Role, "entry arc role");
            AssertEqual(MotionType.Arc, r.Motions[7].Type, "exit arc type");
            AssertEqual(MotionRole.Exit, r.Motions[7].Role, "exit arc role");
            AssertNear(40.0 + 3.0 + 2.0 * arc + 17.0, r.Metrics.TotalLength, 1e-9, "total");
            AssertContinuity(r);
        }

        private static void TestNxFinalRetractLift()
        {
            PlanRequest request = NxRequest(
                Curve("c0", P(0, 0), P(10, 0)),
                Curve("c1", P(0, 5), P(10, 5)));
            request.Params.Engage.Open = EngageKind.Linear;
            request.Params.Retract.Type = RetractKind.Linear;
            request.Params.Retract.Length = 4.0;
            request.Params.Retract.LengthUnit = ValueUnit.Millimeter;
            request.Params.Retract.FinalType = FinalRetractKind.Lift;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(12, r.Motions.Count, "motions");
            AssertEqual(1, r.Motions.Count(m => m.Role == MotionRole.Exit), "only first path has exit");
            AssertTrue(r.Motions.Where(m => m.Role == MotionRole.Exit).All(m => m.Context.PathIndex == 0), "exit path idx");
            Motion last = r.Motions[r.Motions.Count - 1];
            AssertEqual(MotionRole.Retract, last.Role, "last role");
            AssertEqual(MotionType.Rapid, last.Type, "last type");
            AssertNear(10.0, last.Start.X, 1e-9, "last start x");
            AssertNear(5.0, last.Start.Y, 1e-9, "last start y");
            AssertNear(0.0, last.Start.Z, 1e-9, "last start z");
            AssertNear(10.0, last.End.Z, 1e-9, "last end z");
            AssertContinuity(r);
        }

        private static void TestNxInvalidParams()
        {
            PlanRequest cycle = NxRequest(SquareCurve());
            cycle.Params.Engage.Closed = EngageKind.SameAsOpen;
            cycle.Params.Engage.Open = EngageKind.SameAsClosed;
            PlanResult r1 = new TrtPlanner().Plan(cycle);
            AssertFalse(r1.Success, "cycle should fail");
            AssertEqual(0, r1.Motions.Count, "cycle motions");
            AssertTrue(HasCode(r1, "TRT-E-ENTRY-001"), "cycle code");

            PlanRequest zeroTool = NxRequest(Curve("c0", P(0, 0), P(10, 0)));
            zeroTool.Tool.Diameter = 0.0;
            PlanResult r2 = new TrtPlanner().Plan(zeroTool);
            AssertFalse(r2.Success, "zero tool should fail");
            AssertTrue(HasCode(r2, "TRT-E-ENTRY-001"), "zero tool code");

            PlanRequest badArc = NxRequest(Curve("c0", P(0, 0), P(10, 0)));
            badArc.Params.Engage.ArcAngleDeg = 200.0;
            PlanResult r3 = new TrtPlanner().Plan(badArc);
            AssertFalse(r3.Success, "bad arc angle should fail");
            AssertTrue(HasCode(r3, "TRT-E-ENTRY-001"), "bad arc code");

            PlanRequest badRamp = NxRequest(SquareCurve());
            badRamp.Params.Engage.RampAngleDeg = 90.0;
            PlanResult r4 = new TrtPlanner().Plan(badRamp);
            AssertFalse(r4.Success, "bad ramp angle should fail");
            AssertTrue(HasCode(r4, "TRT-E-ENTRY-001"), "bad ramp code");

            PlanRequest badEnum = NxRequest(SquareCurve());
            badEnum.Params.Engage.Closed = (EngageKind)99;
            PlanResult r5 = new TrtPlanner().Plan(badEnum);
            AssertFalse(r5.Success, "bad enum should fail");
            AssertTrue(HasCode(r5, "TRT-E-ENTRY-001"), "bad enum code");

            PlanRequest badRetract = NxRequest(SquareCurve());
            badRetract.Params.Retract.Type = (RetractKind)99;
            PlanResult r6 = new TrtPlanner().Plan(badRetract);
            AssertFalse(r6.Success, "bad retract should fail");
            AssertTrue(HasCode(r6, "TRT-E-ENTRY-001"), "bad retract code");
        }

        // ------------------------------------------------------------------
        // 径向分层（附加刀路）
        // ------------------------------------------------------------------

        /// <summary>PassCount=0 时行为与之前完全一致（回归保护）。</summary>
        private static void TestRadialZeroUnchanged()
        {
            PlanRequest request = BaseRequest(
                Curve("c0", P(105, 105), P(105, -5)),
                Curve("c1", P(-5, 105), P(-5, -5)));
            request.Params.Radial.PassCount = 0;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertNear(375.56349186104046, r.Metrics.TotalLength, 1e-9, "baseline unchanged");
            AssertEqual(2, r.Metrics.CurveCount, "curve count");
            AssertEqual(0, r.Metrics.RadialPassCount, "radial pass count");
        }

        /// <summary>开放折线：2 条附加刀路，沿前进方向左侧各偏置 10 / 20 mm。</summary>
        private static void TestRadialOpenLine()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(105, 105), P(105, -5)));
            request.Params.Radial.PassCount = 2;
            request.Params.Radial.Step = 10.0;
            request.Params.Radial.ToLeft = true;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertEqual(3, r.Metrics.CurveCount, "curve count");
            AssertEqual(2, r.Metrics.RadialPassCount, "radial pass count");
            AssertEqual(3, r.Metrics.CutMoveCount, "cut count");
            AssertNear(330.0, r.Metrics.CutLength, 1e-9, "cut length");
            AssertTrue(HasCode(r, "TRT-I-RADIAL-001"), "radial info");

            // 基准 X=105，左侧 = +X（方向 -Y 的左手法向）
            var cuts = r.Motions.Where(m => m.Role == MotionRole.Cut).ToList();
            AssertNear(105.0, cuts[0].Start.X, 1e-9, "base x");
            AssertNear(115.0, cuts[1].Start.X, 1e-9, "pass1 x");
            AssertNear(125.0, cuts[2].Start.X, 1e-9, "pass2 x");
            AssertEqual("c0", cuts[0].Context.CurveId, "base curve id");
            AssertEqual("c0#R1", cuts[1].Context.CurveId, "pass1 curve id");
            AssertEqual("c0#R2", cuts[2].Context.CurveId, "pass2 curve id");
        }

        /// <summary>方向 = 右：偏置到 -X。</summary>
        private static void TestRadialDirectionRight()
        {
            PlanRequest request = BaseRequest(Curve("c0", P(105, 105), P(105, -5)));
            request.Params.Radial.PassCount = 1;
            request.Params.Radial.Step = 10.0;
            request.Params.Radial.ToLeft = false;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            var cuts = r.Motions.Where(m => m.Role == MotionRole.Cut).ToList();
            AssertNear(105.0, cuts[0].Start.X, 1e-9, "base x");
            AssertNear(95.0, cuts[1].Start.X, 1e-9, "pass1 x");
        }

        /// <summary>闭合环：偏置后仍是闭合环，首尾点重合。</summary>
        private static void TestRadialClosedRing()
        {
            PlanRequest request = BaseRequest(Curve("sq", P(0, 0), P(10, 0), P(10, 10), P(0, 10), P(0, 0)));
            request.Params.Radial.PassCount = 1;
            request.Params.Radial.Step = 2.0;
            request.Params.Radial.ToLeft = true;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success");
            AssertEqual(2, r.Metrics.CurveCount, "curve count");

            var cuts = r.Motions.Where(m => m.Role == MotionRole.Cut).ToList();
            // 正方形逆时针：左手法向指向环外 → X/Y 各 +2
            AssertNear(2.0, cuts[4].Start.X, 1e-9, "ring pass start x");
            AssertNear(2.0, cuts[4].Start.Y, 1e-9, "ring pass start y");
            // 环上最后一点回到起点（首尾重合）
            AssertNear(cuts[4].Start.X, cuts[7].End.X, 1e-9, "ring closed x");
            AssertNear(cuts[4].Start.Y, cuts[7].End.Y, 1e-9, "ring closed y");
        }

        /// <summary>步距非法 / 道次数非法 / 非轮廓模式 → 明确报错。</summary>
        private static void TestRadialInvalid()
        {
            PlanRequest badStep = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            badStep.Params.Radial.PassCount = 1;
            badStep.Params.Radial.Step = 0.0;
            PlanResult r1 = new TrtPlanner().Plan(badStep);
            AssertFalse(r1.Success, "zero step should fail");
            AssertTrue(HasCode(r1, "TRT-E-RADIAL-003"), "bad step code: " + DiagText(r1));

            PlanRequest negStep = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            negStep.Params.Radial.PassCount = 1;
            negStep.Params.Radial.Step = -5.0;
            PlanResult r2 = new TrtPlanner().Plan(negStep);
            AssertFalse(r2.Success, "negative step should fail");
            AssertTrue(HasCode(r2, "TRT-E-RADIAL-003"), "negative step code: " + DiagText(r2));

            PlanRequest negCount = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            negCount.Params.Radial.PassCount = -1;
            PlanResult r3 = new TrtPlanner().Plan(negCount);
            AssertFalse(r3.Success, "negative count should fail");
            AssertTrue(HasCode(r3, "TRT-E-RADIAL-001"), "negative count code: " + DiagText(r3));

            PlanRequest tooMany = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            tooMany.Params.Radial.PassCount = 999;
            PlanResult r4 = new TrtPlanner().Plan(tooMany);
            AssertFalse(r4.Success, "too many should fail");
            AssertTrue(HasCode(r4, "TRT-E-RADIAL-002"), "too many code: " + DiagText(r4));

            PlanRequest wrongPattern = BaseRequest(Curve("c0", P(0, 0), P(10, 0)));
            wrongPattern.Params.Pattern = PatternKind.Raster;
            wrongPattern.Params.Radial.PassCount = 1;
            wrongPattern.Params.Radial.Step = 5.0;
            PlanResult r5 = new TrtPlanner().Plan(wrongPattern);
            AssertFalse(r5.Success, "raster + radial should fail");
            AssertTrue(HasCode(r5, "TRT-E-RADIAL-004"), "wrong pattern code: " + DiagText(r5));
        }

        /// <summary>v3（SchemaVersion=3）：每条附加道次同样有进刀/退刀/安全高度，运动连续。</summary>
        private static void TestRadialNxV3()
        {
            PlanRequest request = NxRequest(SquareCurve());
            request.Params.Radial.PassCount = 2;
            request.Params.Radial.Step = 3.0;
            request.Params.Radial.ToLeft = true;
            PlanResult r = new TrtPlanner().Plan(request);

            AssertTrue(r.Success, "expected success: " + DiagText(r));
            AssertEqual(3, r.Metrics.CurveCount, "curve count");
            AssertEqual(2, r.Metrics.RadialPassCount, "radial pass count");
            AssertContinuity(r);
            // 三条道次各自有进刀运动
            var engages = r.Motions.Where(m => m.Role == MotionRole.Entry || m.Role == MotionRole.Plunge).ToList();
            AssertTrue(engages.Count >= 3, "each pass needs an entry: " + engages.Count);
            AssertTrue(HasCode(r, "TRT-I-RADIAL-001"), "radial info");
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

        private static TrajectoryCurve ClosedCurve()
        {
            return Curve("closed", P(0, 0), P(10, 0), P(10, 10), P(0, 0));
        }

        private static TrajectoryCurve SquareCurve()
        {
            return Curve("sq", P(0, 0), P(10, 0), P(10, 10), P(0, 10), P(0, 0));
        }

        private static PlanRequest NxRequest(params TrajectoryCurve[] curves)
        {
            PlanRequest request = BaseRequest(curves);
            request.SchemaVersion = 3;
            request.Params.SafeClearance = 10.0;
            return request;
        }

        private static PlanRequest SafeRequest(params TrajectoryCurve[] curves)
        {
            PlanRequest request = BaseRequest(curves);
            request.SchemaVersion = 2;
            request.Params.SafeClearance = 10.0;
            request.Params.ClosedEntry = EntryKind.Helix;
            request.Params.OpenEntry = EntryKind.Arc;
            request.Params.HelixRadius = 5.0;
            request.Params.HelixPitch = 5.0;
            request.Params.RampAngleDeg = 30.0;
            request.Params.ArcRadius = 5.0;
            request.Params.LeadInLength = 5.0;
            return request;
        }

        private static bool HasCode(PlanResult result, string code)
        {
            return result.Diagnostics.Any(d => d.Code == code);
        }

        private static string DiagText(PlanResult result)
        {
            return string.Join(" | ", result.Diagnostics.Select(d => d.Code + ": " + d.Message));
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
