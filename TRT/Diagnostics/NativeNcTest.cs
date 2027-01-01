using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NXOpen;
using NXOpen.CAM;
using CamOperation = NXOpen.CAM.Operation;
using IOPath = System.IO.Path;

namespace TRT;

/// <summary>
/// 原生模板非切削接入验收（--test-native-nc &lt;副本.prt&gt;）：
/// 在 NX 内新建平面铣/型腔铣/等高轮廓铣，父 builder Commit 前后读回 NonCuttingBuilder，
/// 只校验当前进刀/退刀类型实际使用的字段（NX 2606 对不适用字段会重置为默认值），
/// 并保存、关闭、重开再次读回。不生成刀路；生成与显示由用户 UI 实测覆盖。
/// </summary>
internal static class NativeNcTest
{
    private enum Kind { Planar, Cavity, ZLevel }

    private sealed class Expected
    {
        public string Name = "";
        public Kind Kind;
        public ToolpathSettings Settings = new ToolpathSettings();
        public NcmPlanarEngRetBuilder.EngRetTypes Closed;
        public NcmPlanarEngRetBuilder.EngRetTypes Open;
        public NcmPlanarEngRetBuilder.EngRetTypes Retract;
        public NcmPlanarEngRetBuilder.EngRetTypes Final;
        public NcmPlanarEngRetBuilder.MeasureHeightFrom HeightFrom;

        public double EngageHeight;
        public ParamValueIntent EngageHeightIntent;

        public double? ClosedDiameter; public ParamValueIntent ClosedDiameterIntent;
        public double? ClosedRampAngle;
        public double? ClosedLength; public ParamValueIntent ClosedLengthIntent;
        public double? ClosedRadius; public ParamValueIntent ClosedRadiusIntent; public double? ClosedArcAngle;

        public double? OpenLength; public ParamValueIntent OpenLengthIntent;
        public double? OpenRadius; public ParamValueIntent OpenRadiusIntent; public double? OpenArcAngle;

        public double? RetractLength; public ParamValueIntent RetractLengthIntent;
        public double? RetractRadius; public ParamValueIntent RetractRadiusIntent; public double? RetractArcAngle;
        public double SafeDistance;
    }

    private sealed class Snapshot
    {
        public NcmPlanarEngRetBuilder.EngRetTypes Closed;
        public NcmPlanarEngRetBuilder.EngRetTypes Open;
        public NcmPlanarEngRetBuilder.EngRetTypes Retract;
        public NcmPlanarEngRetBuilder.EngRetTypes Final;
        public NcmPlanarEngRetBuilder.MeasureHeightFrom ClosedHeightFrom;
        public NcmPlanarEngRetBuilder.MeasureHeightFrom OpenHeightFrom;
        public double ClosedHeight;
        public ParamValueIntent ClosedHeightIntent;
        public double OpenHeight;
        public ParamValueIntent OpenHeightIntent;

        public double ClosedDiameter; public ParamValueIntent ClosedDiameterIntent;
        public double ClosedRampAngle; public double ClosedRampAngleBuilder;
        public double ClosedLength; public ParamValueIntent ClosedLengthIntent;
        public double ClosedRadius; public ParamValueIntent ClosedRadiusIntent; public double ClosedArcAngle;

        public double OpenLength; public ParamValueIntent OpenLengthIntent;
        public double OpenRadius; public ParamValueIntent OpenRadiusIntent; public double OpenArcAngle;

        public double RetractLength; public ParamValueIntent RetractLengthIntent;
        public double RetractRadius; public ParamValueIntent RetractRadiusIntent; public double RetractArcAngle;
        public double SafeDistance;
        public NcmClearanceBuilder.ClearanceTypes ClearanceType;
    }

    public static void Run(string? partPath)
    {
        var report = new List<string>();
        Action<string> log = s => { Console.WriteLine(s); report.Add(s); };
        string? reportPath = null;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath))
            {
                log("用法: TRT.exe --test-native-nc <副本.prt>");
                return;
            }
            partPath = partPath!.Trim('"');
            if (string.Equals(IOPath.GetFileName(partPath), "Test1_ui.prt", StringComparison.OrdinalIgnoreCase))
            {
                log("[失败] 请使用测试副本（不要直接对 Test1_ui.prt 运行；本命令会保存/关闭部件）。");
                return;
            }
            reportPath = IOPath.Combine(IOPath.GetDirectoryName(partPath) ?? ".", "native-nctest_result.txt");

            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;
            Part w = OpenOrGet(s, partPath);
            s.Parts.SetWork(w);
            CAMSetup? setup = w.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); return; }

            log("=== 创建 5 个原生模板非切削测试工序 ===");
            var expected = BuildCases();
            bool createPass = true;
            foreach (Expected e in expected)
            {
                (string type, string subtype) = e.Kind switch
                {
                    Kind.Planar => ("mill_planar", "PLANAR_MILL"),
                    Kind.Cavity => ("mill_contour", "CAVITY_MILL"),
                    _ => ("mill_contour", "ZLEVEL_PROFILE_STEEP")
                };
                bool ok = OpCreate.OnPart(s, w, type, subtype, e.Name, "D12", e.Settings,
                    default, log, skipGenerate: true);
                if (!ok)
                {
                    log($"  [失败] {e.Name}: {OpCreate.LastFailure}");
                    createPass = false;
                }
            }

            // 切类型残留回归：模拟 UI 在平面铣选过边界/底面/切削区域后切到型腔铣/平面铣，
            // 把上一类型的 Tag 仍传给 OpCreate；OpCreate 必须按工序类型忽略不兼容的遗留几何。
            if (createPass && TryFindEdgeFaceTags(w, out Tag edgeTag, out Tag faceTag))
            {
                var staleCavitySpec = Base("TRT_NC_STALE_CAVITY", "型腔铣");
                bool staleCavityOk = OpCreate.OnPart(s, w, "mill_contour", "CAVITY_MILL",
                    "TRT_NC_STALE_CAVITY", "D12", staleCavitySpec, default, log, skipGenerate: true,
                    boundaryTags: new[] { edgeTag }, floorTag: faceTag, trajectoryTags: new[] { edgeTag });
                log($"[切类型残留] 型腔铣携带平面铣边界/底面/轨迹边遗留参数: {Mark(staleCavityOk)}"
                    + (staleCavityOk ? "" : " — " + OpCreate.LastFailure));
                if (!staleCavityOk) createPass = false;

                var stalePlanarSpec = Base("TRT_NC_STALE_PLANAR", "平面铣");
                bool stalePlanarOk = OpCreate.OnPart(s, w, "mill_planar", "PLANAR_MILL",
                    "TRT_NC_STALE_PLANAR", "D12", stalePlanarSpec, default, log, skipGenerate: true,
                    faceSets: new List<Tag[]> { new[] { faceTag } });
                log($"[切类型残留] 平面铣携带切削区域遗留参数: {Mark(stalePlanarOk)}"
                    + (stalePlanarOk ? "" : " — " + OpCreate.LastFailure));
                if (!stalePlanarOk) createPass = false;
            }
            else if (createPass)
            {
                log("[切类型残留] 未找到可用的边/面 Tag，跳过回归");
                createPass = false;
            }

            bool beforeSaveOk = createPass && VerifyAll(setup, expected, log, "创建后");
            log("=== 保存 / 关闭 / 重开 ===");
            s.Parts.SaveAll(out bool modified, out PartSaveStatus saveStatus);
            log($"  SaveAll: modified={modified}, status={saveStatus}");
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
            log("  部件已关闭");

            w = (Part)s.Parts.OpenBaseDisplay(partPath, out _);
            s.Parts.SetWork(w);
            setup = w.CAMSetup;
            bool reopenOk = setup != null && VerifyAll(setup!, expected, log, "重开读回");
            bool allPass = beforeSaveOk && reopenOk;
            log("RESULT: " + (allPass ? "PASS" : "FAIL"));
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
            log("RESULT: FAIL");
        }
        finally
        {
            if (!string.IsNullOrEmpty(reportPath))
            {
                try { File.WriteAllText(reportPath!, string.Join(Environment.NewLine, report), new UTF8Encoding(false)); } catch { }
            }
        }
    }

    private static List<Expected> BuildCases()
    {
        // 1. 平面铣：全默认（Helix/Arc、SameAsEngage/SameAsDefault），只改安全距离。
        var planarSpec = Base("TRT_NC_PLANAR", "平面铣");
        planarSpec.SafeClearance = 12.5m;
        var e1 = ExpectedFrom("TRT_NC_PLANAR", Kind.Planar, planarSpec);
        e1.Closed = NcmPlanarEngRetBuilder.EngRetTypes.Helical;
        e1.Open = NcmPlanarEngRetBuilder.EngRetTypes.Arc;
        e1.Retract = NcmPlanarEngRetBuilder.EngRetTypes.SameAsEngage;
        e1.Final = NcmPlanarEngRetBuilder.EngRetTypes.SameAsDefault;
        e1.EngageHeight = 3; e1.EngageHeightIntent = ParamValueIntent.PartUnits;
        e1.HeightFrom = NcmPlanarEngRetBuilder.MeasureHeightFrom.PreviousLevel;
        e1.ClosedDiameter = 90; e1.ClosedDiameterIntent = ParamValueIntent.ToolDep;
        e1.ClosedRampAngle = 15;
        e1.OpenRadius = 50; e1.OpenRadiusIntent = ParamValueIntent.ToolDep; e1.OpenArcAngle = 90;
        e1.SafeDistance = 12.5;

        // 2. 型腔铣：沿形状斜进刀 / 开放线性 / 圆弧退刀 / 与退刀相同，含 mm 与 % 混用。
        var cavitySpec = Base("TRT_NC_CAVITY", "型腔铣");
        cavitySpec.SafeClearance = 8.5m;
        cavitySpec.EngageClosed = "沿形状斜进刀";
        cavitySpec.EngageOpen = "线性";
        cavitySpec.EngageRampAngle = 22m;
        cavitySpec.EngageHeight = 4.5m;
        cavitySpec.EngageHeightFrom = "当前层";
        cavitySpec.EngageLeadLength = 7.5m;
        cavitySpec.EngageLeadLengthUnit = "MM";
        cavitySpec.RetractType = "圆弧";
        cavitySpec.RetractFinalType = "与退刀相同";
        cavitySpec.RetractArcRadius = 5.5m;
        cavitySpec.RetractArcRadiusUnit = "MM";
        cavitySpec.RetractArcAngle = 80m;
        var e2 = ExpectedFrom("TRT_NC_CAVITY", Kind.Cavity, cavitySpec);
        e2.Closed = NcmPlanarEngRetBuilder.EngRetTypes.RampOnShape;
        e2.Open = NcmPlanarEngRetBuilder.EngRetTypes.Linear;
        e2.Retract = NcmPlanarEngRetBuilder.EngRetTypes.Arc;
        e2.Final = NcmPlanarEngRetBuilder.EngRetTypes.SameAsDefault;
        e2.EngageHeight = 4.5; e2.EngageHeightIntent = ParamValueIntent.PartUnits;
        e2.HeightFrom = NcmPlanarEngRetBuilder.MeasureHeightFrom.CurrentLevel;
        e2.ClosedRampAngle = 22;
        e2.OpenLength = 7.5; e2.OpenLengthIntent = ParamValueIntent.PartUnits;
        e2.RetractRadius = 5.5; e2.RetractRadiusIntent = ParamValueIntent.PartUnits; e2.RetractArcAngle = 80;
        e2.SafeDistance = 8.5;

        // 3. 等高：插削 / 开放无 / 抬刀 / 最终抬刀。
        var zlevelSpec = Base("TRT_NC_ZLEVEL", "等高轮廓铣");
        zlevelSpec.SafeClearance = 6.5m;
        zlevelSpec.EngageClosed = "插削";
        zlevelSpec.EngageOpen = "无";
        zlevelSpec.EngageHeight = 2.5m;
        zlevelSpec.EngageHeightFrom = "当前层";
        zlevelSpec.RetractType = "抬刀";
        zlevelSpec.RetractFinalType = "抬刀";
        var e3 = ExpectedFrom("TRT_NC_ZLEVEL", Kind.ZLevel, zlevelSpec);
        e3.Closed = NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift;
        e3.Open = NcmPlanarEngRetBuilder.EngRetTypes.None;
        e3.Retract = NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift;
        e3.Final = NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift;
        e3.EngageHeight = 2.5; e3.EngageHeightIntent = ParamValueIntent.PartUnits;
        e3.HeightFrom = NcmPlanarEngRetBuilder.MeasureHeightFrom.CurrentLevel;
        e3.SafeDistance = 6.5;

        // 4. 平面铣：封闭“与开放区域相同”→ 解析成 Linear，封闭/开放两边长度都要写入。
        var relativeSpec = Base("TRT_NC_RELATIVE", "平面铣");
        relativeSpec.EngageClosed = "与开放区域相同";
        relativeSpec.EngageOpen = "线性";
        relativeSpec.EngageLeadLength = 6.5m;
        relativeSpec.EngageLeadLengthUnit = "MM";
        relativeSpec.EngageHeight = 3.5m;
        var e4 = ExpectedFrom("TRT_NC_RELATIVE", Kind.Planar, relativeSpec);
        e4.Closed = NcmPlanarEngRetBuilder.EngRetTypes.Linear;
        e4.Open = NcmPlanarEngRetBuilder.EngRetTypes.Linear;
        e4.Retract = NcmPlanarEngRetBuilder.EngRetTypes.SameAsEngage;
        e4.Final = NcmPlanarEngRetBuilder.EngRetTypes.SameAsDefault;
        e4.EngageHeight = 3.5; e4.EngageHeightIntent = ParamValueIntent.PartUnits;
        e4.HeightFrom = NcmPlanarEngRetBuilder.MeasureHeightFrom.PreviousLevel;
        e4.ClosedLength = 6.5; e4.ClosedLengthIntent = ParamValueIntent.PartUnits;
        e4.OpenLength = 6.5; e4.OpenLengthIntent = ParamValueIntent.PartUnits;
        e4.SafeDistance = 10;

        // 5. 平面铣：开放“与封闭区域相同”保留原生 SameAsClosed；退刀线性 + 最终抬刀。
        var openInheritSpec = Base("TRT_NC_OPENINH", "平面铣");
        openInheritSpec.SafeClearance = 9m;
        openInheritSpec.EngageClosed = "螺旋";
        openInheritSpec.EngageOpen = "与封闭区域相同";
        openInheritSpec.EngageHelixDiameter = 75m;
        openInheritSpec.EngageHelixDiameterUnit = "TOOL_PERCENT";
        openInheritSpec.EngageRampAngle = 18m;
        openInheritSpec.EngageHeight = 2.2m;
        openInheritSpec.EngageHeightFrom = "当前层";
        openInheritSpec.RetractType = "线性";
        openInheritSpec.RetractLength = 4.5m;
        openInheritSpec.RetractLengthUnit = "MM";
        openInheritSpec.RetractFinalType = "抬刀";
        var e5 = ExpectedFrom("TRT_NC_OPENINH", Kind.Planar, openInheritSpec);
        e5.Closed = NcmPlanarEngRetBuilder.EngRetTypes.Helical;
        e5.Open = NcmPlanarEngRetBuilder.EngRetTypes.SameAsClosed;
        e5.Retract = NcmPlanarEngRetBuilder.EngRetTypes.Linear;
        e5.Final = NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift;
        e5.EngageHeight = 2.2; e5.EngageHeightIntent = ParamValueIntent.PartUnits;
        e5.HeightFrom = NcmPlanarEngRetBuilder.MeasureHeightFrom.CurrentLevel;
        e5.ClosedDiameter = 75; e5.ClosedDiameterIntent = ParamValueIntent.ToolDep;
        e5.ClosedRampAngle = 18;
        e5.RetractLength = 4.5; e5.RetractLengthIntent = ParamValueIntent.PartUnits;
        e5.SafeDistance = 9;

        return new List<Expected> { e1, e2, e3, e4, e5 };
    }

    private static ToolpathSettings Base(string name, string opType) => new ToolpathSettings
    {
        OperationName = name,
        OperationType = opType,
        ProcessType = "铣削",
        ToolName = "D12",
        CutPattern = "轮廓",
        StepoverType = "恒定",
        Stepover = 70m,
        CutDepthType = "恒定",
        DepthPerCut = 1m,
        FeedRate = 1000m,
        SpindleRpm = 3000m
    };

    private static Expected ExpectedFrom(string name, Kind kind, ToolpathSettings st) =>
        new Expected { Name = name, Kind = kind, Settings = st };

    private static bool VerifyAll(CAMSetup setup, List<Expected> expected, Action<string> log, string phase)
    {
        bool all = true;
        foreach (Expected e in expected)
        {
            CamOperation? op = setup.CAMOperationCollection.ToArray()
                .OfType<CamOperation>()
                .FirstOrDefault(x => x.Name.StartsWith(e.Name, StringComparison.OrdinalIgnoreCase));
            if (op == null) { log($"  [{phase}] {e.Name}: 找不到工序 FAIL"); all = false; continue; }
            Snapshot? sn = Read(setup, op, e.Kind, log);
            if (sn == null) { all = false; continue; }
            bool ok = Check(e, sn, log, phase);
            log($"  [{phase}] {op.Name}: {Mark(ok)}");
            all &= ok;
        }
        return all;
    }

    private static bool Check(Expected e, Snapshot s, Action<string> log, string phase)
    {
        var bad = new List<string>();
        void Eq<T>(string name, T actual, T expected) where T : notnull
        {
            if (!EqualityComparer<T>.Default.Equals(actual, expected))
                bad.Add($"{name}={actual}（预期 {expected}）");
        }
        void Num(string name, double actual, double expected)
        {
            if (Math.Abs(actual - expected) > 1e-4) bad.Add($"{name}={F(actual)}（预期 {F(expected)}）");
        }

        Eq("封闭类型", s.Closed, e.Closed);
        Eq("开放类型", s.Open, e.Open);
        Eq("退刀类型", s.Retract, e.Retract);
        Eq("最终退刀", s.Final, e.Final);

        // 高度/高度起点：封闭、开放两边都写（开放为“与封闭区域相同”时 NX 可能不保留，跳过开放侧检查）。
        Eq("封闭高度单位", s.ClosedHeightIntent, e.EngageHeightIntent); Num("封闭高度", s.ClosedHeight, e.EngageHeight);
        Eq("封闭高度起点", s.ClosedHeightFrom, e.HeightFrom);
        if (e.Open != NcmPlanarEngRetBuilder.EngRetTypes.SameAsClosed &&
            e.Open != NcmPlanarEngRetBuilder.EngRetTypes.None)
        {
            Eq("开放高度单位", s.OpenHeightIntent, e.EngageHeightIntent); Num("开放高度", s.OpenHeight, e.EngageHeight);
            Eq("开放高度起点", s.OpenHeightFrom, e.HeightFrom);
        }

        if (e.ClosedDiameter.HasValue)
        {
            Eq("封闭螺旋直径单位", s.ClosedDiameterIntent, e.ClosedDiameterIntent);
            Num("封闭螺旋直径", s.ClosedDiameter, e.ClosedDiameter!.Value);
        }
        if (e.ClosedRampAngle.HasValue)
        {
            Num("封闭斜坡角builder", s.ClosedRampAngleBuilder, e.ClosedRampAngle!.Value);
            Num("封闭斜坡角scalar", s.ClosedRampAngle, e.ClosedRampAngle!.Value);
        }
        if (e.ClosedLength.HasValue)
        {
            Eq("封闭线性单位", s.ClosedLengthIntent, e.ClosedLengthIntent);
            Num("封闭线性长度", s.ClosedLength, e.ClosedLength!.Value);
        }
        if (e.ClosedRadius.HasValue)
        {
            Eq("封闭圆弧单位", s.ClosedRadiusIntent, e.ClosedRadiusIntent);
            Num("封闭圆弧半径", s.ClosedRadius, e.ClosedRadius!.Value);
            if (e.ClosedArcAngle.HasValue) Num("封闭弧角", s.ClosedArcAngle, e.ClosedArcAngle!.Value);
        }

        if (e.OpenLength.HasValue)
        {
            Eq("开放线性单位", s.OpenLengthIntent, e.OpenLengthIntent);
            Num("开放线性长度", s.OpenLength, e.OpenLength!.Value);
        }
        if (e.OpenRadius.HasValue)
        {
            Eq("开放圆弧单位", s.OpenRadiusIntent, e.OpenRadiusIntent);
            Num("开放圆弧半径", s.OpenRadius, e.OpenRadius!.Value);
            if (e.OpenArcAngle.HasValue) Num("开放弧角", s.OpenArcAngle, e.OpenArcAngle!.Value);
        }

        if (e.RetractLength.HasValue)
        {
            Eq("退刀线性单位", s.RetractLengthIntent, e.RetractLengthIntent);
            Num("退刀线性长度", s.RetractLength, e.RetractLength!.Value);
        }
        if (e.RetractRadius.HasValue)
        {
            Eq("退刀圆弧单位", s.RetractRadiusIntent, e.RetractRadiusIntent);
            Num("退刀圆弧半径", s.RetractRadius, e.RetractRadius!.Value);
            if (e.RetractArcAngle.HasValue) Num("退刀弧角", s.RetractArcAngle, e.RetractArcAngle!.Value);
        }

        Eq("安全距离类型", s.ClearanceType, NcmClearanceBuilder.ClearanceTypes.Automatic);
        Num("安全距离", s.SafeDistance, e.SafeDistance);
        if (bad.Count > 0)
        {
            log($"    [{phase}] {e.Name} 差异: " + string.Join("；", bad));
            return false;
        }
        return true;
    }

    private static Snapshot? Read(CAMSetup setup, CamOperation op, Kind kind, Action<string> log)
    {
        object? b = kind switch
        {
            Kind.Planar => setup.CAMOperationCollection.CreatePlanarMillingBuilder(op),
            Kind.Cavity => setup.CAMOperationCollection.CreateCavityMillingBuilder(op),
            _ => setup.CAMOperationCollection.CreateZlevelMillingBuilder(op)
        };
        try
        {
            if (b is not PlanarOperationBuilder pb) { log("    读回失败：不是 PlanarOperationBuilder"); return null; }
            NcmPlanarBuilder nc = pb.NonCuttingBuilder;
            NcmPlanarEngRetBuilder c = nc.EngageClosedAreaBuilder;
            NcmPlanarEngRetBuilder o = nc.EngageOpenAreaBuilder;
            NcmPlanarEngRetBuilder r = nc.RetractAreaBuilder;
            return new Snapshot
            {
                Closed = c.EngRetType,
                Open = o.EngRetType,
                Retract = r.EngRetType,
                Final = nc.RetractFinalBuilder.EngRetType,
                ClosedHeight = c.HeightBuilder.Value,
                ClosedHeightIntent = c.HeightBuilder.Intent,
                ClosedHeightFrom = c.HeightFrom,
                OpenHeight = o.HeightBuilder.Value,
                OpenHeightIntent = o.HeightBuilder.Intent,
                OpenHeightFrom = o.HeightFrom,
                ClosedDiameter = c.DiameterBuilder.Value,
                ClosedDiameterIntent = c.DiameterBuilder.Intent,
                ClosedRampAngle = c.RampAngle,
                ClosedRampAngleBuilder = c.HelicalRampAngleBuilder.Value,
                ClosedLength = c.LengthBuilder.Value,
                ClosedLengthIntent = c.LengthBuilder.Intent,
                ClosedRadius = c.RadiusBuilder.Value,
                ClosedRadiusIntent = c.RadiusBuilder.Intent,
                ClosedArcAngle = c.ArcAngle,
                OpenLength = o.LengthBuilder.Value,
                OpenLengthIntent = o.LengthBuilder.Intent,
                OpenRadius = o.RadiusBuilder.Value,
                OpenRadiusIntent = o.RadiusBuilder.Intent,
                OpenArcAngle = o.ArcAngle,
                RetractLength = r.LengthBuilder.Value,
                RetractLengthIntent = r.LengthBuilder.Intent,
                RetractRadius = r.RadiusBuilder.Value,
                RetractRadiusIntent = r.RadiusBuilder.Intent,
                RetractArcAngle = r.ArcAngle,
                ClearanceType = nc.ClearanceBuilder.ClearanceType,
                SafeDistance = nc.ClearanceBuilder.SafeDistance
            };
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("    读回异常: " + actual.GetType().Name + ": " + actual.Message);
            return null;
        }
        finally
        {
            try { b?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b, null); } catch { }
        }
    }

    private static Part OpenOrGet(Session s, string path)
    {
        string name = IOPath.GetFileNameWithoutExtension(path);
        try
        {
            foreach (TaggedObject o in s.Parts.ToArray())
                if (o is Part p && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return p;
        }
        catch { }
        Part w = (Part)s.Parts.OpenBaseDisplay(path, out _);
        s.Parts.SetWork(w);
        return w;
    }

    /// <summary>
    /// 刀具侧探针（--probe-toolside &lt;副本.prt&gt;）：
    /// 1) 平面铣按 开/左侧/右侧 建工序，读回 NX BoundarySet.ToolSide/ToolPosition；
    /// 2) 全功能加工按 开/左侧/右侧 生成，校验 UDOP 日志偏移半径 + 刀轨长度一致性（直线平移长度不变）。
    /// </summary>
    public static void ProbeToolSide(string? partPath)
    {
        Action<string> log = Console.WriteLine;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath)) { log("用法: TRT.exe --probe-toolside <副本.prt>"); return; }
            partPath = partPath!.Trim('"');
            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;
            Part w = OpenOrGet(s, partPath);
            s.Parts.SetWork(w);
            CAMSetup? setup = w.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); return; }

            if (!TryFindEdgeFaceTags(w, out Tag edgeTag, out Tag faceTag))
            {
                log("[失败] 未找到可用的边/面 Tag，无法探针");
                return;
            }
            bool allOk = true;

            // ---- 1. 平面铣边界读回 ----
            // NX 模型：集合级 ToolSide（InsideOrLeft/OutsideOrRight）管左/右；成员级 ToolPosition 管对中(0)/相切(1)。
            log("=== 平面铣刀具侧：集合 ToolSide + 成员 ToolPosition 读回 ===");
            var planarCases = new (string side, bool expectRight, int posExp)[]
            {
                ("开", false, 0),
                ("左侧", false, 1),
                ("右侧", true, 1)
            };
            if (!TryFindTopBottomFaces(w, out _, out Tag bottomFaceTag))
            {
                log("[失败] 没找到底面");
                return;
            }
            double bottomZ = GetFaceZ(bottomFaceTag);
            double pLenOn = double.NaN, pLenLeft = double.NaN, pLenRight = double.NaN;
            foreach (var (side, expectRight, posExp) in planarCases)
            {
                var st = Base("TRT_TS_PLANAR", "平面铣");
                st.ToolSide = side;
                st.OperationName = "TRT_TS_PLANAR_" + side;
                bool ok = OpCreate.OnPart(s, w, "mill_planar", "PLANAR_MILL", st.OperationName, "D12",
                    st, default, log, skipGenerate: false, boundaryTags: new[] { edgeTag },
                    floorTag: bottomFaceTag);
                if (!ok) { log($"  [失败] {side}: {OpCreate.LastFailure}"); allOk = false; continue; }
                CamOperation planarOp = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                    .First(x => x.Name.StartsWith(st.OperationName, StringComparison.OrdinalIgnoreCase));
                object? b = setup.CAMOperationCollection.CreatePlanarMillingBuilder(planarOp);
                try
                {
                    var pb = (PlanarMillingBuilder)b;
                    BoundarySet bs = pb.PartBoundary.BoundaryList.FindItem(0);
                    int actualPos = -1;
                    if (bs.BoundaryMemberList.Length > 0 &&
                        bs.BoundaryMemberList.FindItem(0) is BoundaryMemberSetPlanarMill bm)
                        actualPos = bm.ToolPosition;
                    var expectSide = expectRight
                        ? BoundarySet.ToolSideTypes.OutsideOrRight
                        : BoundarySet.ToolSideTypes.InsideOrLeft;
                    bool ok2 = bs.ToolSide == expectSide && actualPos == posExp;
                    log($"  [{side}] ToolSide={bs.ToolSide}（预期 {expectSide}） 成员 ToolPosition={actualPos}（预期 {posExp}）{Mark(ok2)}");
                    allOk &= ok2;
                }
                finally
                {
                    try { b?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b, null); } catch { }
                }

                // 生成刀路后：量刀轨点到边线的水平距离（仅信息参考，不断言——不同部件边为曲线时此值无固定含义）
                double med = -1; int leftCnt = 0, rightCnt = 0;
                if (MeasureToolSideOffset(planarOp, edgeTag, bottomZ, out med, out leftCnt, out rightCnt))
                    log($"  [{side}] 参考: 刀轨到边线水平距离中位={med:0.###}mm，左={leftCnt} 右={rightCnt}");
                double glen = 0;
                try { glen = planarOp.GetToolpathLength(); } catch { }
                if (side == "开") pLenOn = glen; else if (side == "左侧") pLenLeft = glen; else pLenRight = glen;
            }
            // 集合级 ToolSide 生效的期望：三种刀具侧生成的刀轨不全相同（右侧不再等同开=对中）
            if (!double.IsNaN(pLenOn) && !double.IsNaN(pLenLeft) && !double.IsNaN(pLenRight))
            {
                bool differ = Math.Abs(pLenOn - pLenLeft) > 1e-3 || Math.Abs(pLenOn - pLenRight) > 1e-3;
                log($"  平面铣刀轨长度: 开={F(pLenOn)} 左侧={F(pLenLeft)} 右侧={F(pLenRight)}；右侧已不同于开（非对中）: {Mark(differ)}");
                allOk &= differ;
            }
            else allOk = false;

            // ---- 2. 全功能加工偏移 ----
            log("=== 全功能加工刀具侧：UDOP 偏移 + 刀轨长度 ===");
            string udopDir = IOPath.GetDirectoryName(Environment.GetEnvironmentVariable("TRT_UDOP") ?? "");
            string logFile = IOPath.Combine(string.IsNullOrEmpty(udopDir) ? "." : udopDir, "TRT_UdopTest.log");
            long beforeLen = File.Exists(logFile) ? new FileInfo(logFile).Length : 0;
            double lenOn = double.NaN, lenLeft = double.NaN, lenRight = double.NaN;
            var userCases = new (string side, bool expectOffset)[]
            {
                ("开", false), ("左侧", true), ("右侧", true)
            };
            foreach (var (side, expectOffset) in userCases)
            {
                var st = Base("TRT_TS_USER", "全功能加工");
                st.ToolSide = side;
                st.OperationName = "TRT_TS_USER_" + side;
                st.CutPattern = "轮廓";
                bool ok = OpCreate.OnPart(s, w, "TRT", "FULL-FEATURED_MACHINING", st.OperationName, "D12",
                    st, default, log, skipGenerate: false, trajectoryTags: new[] { edgeTag, edgeTag });
                if (!ok) { log($"  [失败] 全功能加工 {side}: {OpCreate.LastFailure}"); allOk = false; continue; }
                double len = double.NaN;
                try
                {
                    len = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                        .First(x => x.Name.StartsWith(st.OperationName, StringComparison.OrdinalIgnoreCase))
                        .GetToolpathLength();
                }
                catch { }
                log($"  [全功能加工 {side}] 刀轨长度={F(len)}");
                if (side == "开") lenOn = len; else if (side == "左侧") lenLeft = len; else lenRight = len;
            }
            if (double.IsNaN(lenOn) || double.IsNaN(lenLeft) || double.IsNaN(lenRight))
            {
                allOk = false;
            }
            else
            {
                // 仅信息参考：直线边平移后长度不变；曲线边偏移后长度会变，所以不做硬性断言。
                bool same = Math.Abs(lenOn - lenLeft) <= 1e-3 && Math.Abs(lenOn - lenRight) <= 1e-3;
                log($"  [参考] 刀轨长度: 开={F(lenOn)} 左={F(lenLeft)} 右={F(lenRight)}" +
                    (same ? "（直线平移长度不变）" : "（曲线偏移后长度不同属正常）"));
            }
            string logTail = "";
            try
            {
                var fi = new FileInfo(logFile);
                using var fs = fi.OpenRead();
                // 只读本次探针生成期间新增的日志（beforeLen 之后），避免漏掉较早写入的行
                fs.Seek(Math.Min(beforeLen, fi.Length), SeekOrigin.Begin);
                using var sr = new StreamReader(fs, Encoding.UTF8, true);
                logTail = sr.ReadToEnd();
            }
            catch (Exception ex) { log("[警告] 读 UDOP 日志失败: " + ex.Message); }
            bool hasLeft = logTail.Contains("刀具侧=左侧，轨迹整体偏移 R=6 mm");
            bool hasRight = logTail.Contains("刀具侧=右侧，轨迹整体偏移 R=6 mm");
            bool hasOn = logTail.Contains("刀具侧=开（刀具中心压线，无偏置）");
            log($"  UDOP 日志: 左侧偏移={hasLeft} 右侧偏移={hasRight} 开无偏置={hasOn} {Mark(hasLeft && hasRight && hasOn)}");
            allOk &= hasLeft && hasRight && hasOn;

            log("RESULT: " + (allOk ? "PASS" : "FAIL"));
            s.Parts.SaveAll(out _, out _);
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
            log("RESULT: FAIL");
        }
    }

    private static bool TryFindEdgeFaceTags(Part w, out Tag edgeTag, out Tag faceTag)
    {
        edgeTag = default;
        faceTag = default;
        double bestLen = -1;
        try
        {
            foreach (TaggedObject bo in w.Bodies.ToArray())
            {
                if (bo is not Body b) continue;
                if (Convert.ToInt32(faceTag) == 0)
                {
                    foreach (Face f in b.GetFaces()) { faceTag = f.Tag; break; }
                }
                foreach (Edge e in b.GetEdges())
                {
                    double len = 0;
                    try { len = e.GetLength(); } catch { }
                    if (len > bestLen) { bestLen = len; edgeTag = e.Tag; }
                }
            }
        }
        catch { }
        return Convert.ToInt32(edgeTag) != 0 && Convert.ToInt32(faceTag) != 0;
    }

    /// <summary>
    /// <summary>
    /// 修改已有原生工序非切削参数的探针（--probe-edit-existing &lt;副本.prt&gt;）：
    /// 建型腔铣 → 读回非切削参数 → 改若干值 → 写回 + 重新生成刀路 → 再读回校验。
    /// </summary>
    public static void ProbeEditExisting(string? partPath)
    {
        Action<string> log = Console.WriteLine;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath)) { log("用法: TRT.exe --probe-edit-existing <副本.prt>"); return; }
            partPath = partPath!.Trim('"');
            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;
            Part w = OpenOrGet(s, partPath);
            s.Parts.SetWork(w);
            CAMSetup? setup = w.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); return; }

            bool allOk = true;
            log("=== 建型腔铣工序（不生成）===");
            var st = Base("TRT_EDIT_TEST", "型腔铣");
            bool created = OpCreate.OnPart(s, w, "mill_contour", "CAVITY_MILL", "TRT_EDIT_TEST", "D12",
                st, default, log, skipGenerate: true);
            if (!created) { log("[失败] 创建工序失败: " + OpCreate.LastFailure); log("RESULT: FAIL"); return; }
            CamOperation op = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
        .First(x => x.Name.StartsWith("TRT_EDIT_TEST", StringComparison.OrdinalIgnoreCase));

            log("=== 1) 读回当前非切削参数 ===");
            NativeNonCutting.Values? before = OpCreate.ReadNonCutting(setup, op, log);
            if (before == null) { log("[失败] 读回失败"); log("RESULT: FAIL"); return; }
            log($"  读回: 封闭={before.ClosedType} 开放={before.OpenType} 退刀={before.RetractType}/{before.FinalRetractType}"
        + $" 高度={F(before.Height)}/{before.HeightFrom} 安全距离={F(before.SafeClearance)}");

            log("=== 2) 修改参数并写回（同时重新生成刀路）===");
            var st2 = before.ToSettings();
            st2.EngageOpen = "线性";
            st2.EngageLeadLength = 4m;
            st2.EngageLeadLengthUnit = "MM";
            st2.EngageHeight = 5.5m;
            st2.EngageHeightFrom = "当前层";
            st2.RetractType = "线性";
            st2.RetractLength = 3.5m;
            st2.RetractLengthUnit = "MM";
            st2.SafeClearance = 11m;
            bool wrote = OpCreate.ApplyNonCuttingToExisting(setup, op, st2, log);
            if (!wrote) { log("[失败] 写回失败: " + OpCreate.LastFailure); allOk = false; }

            log("=== 3) 再读回校验 ===");
            NativeNonCutting.Values? after = OpCreate.ReadNonCutting(setup, op, log);
            if (after == null) { log("[失败] 写回后读回失败"); allOk = false; }
            else
            {
                void Chk(string name, object actual, object expect)
                {
                    bool ok = Equals(actual, expect);
                    if (!ok) allOk = false;
                    log($"  {name}={actual}（预期 {expect}）{Mark(ok)}");
                }
                Chk("开放进刀", after.OpenType, "线性");
                Chk("开放线性长度", F(after.LeadLength), F(4));
                Chk("开放线性单位", after.LeadLengthUnit, "MM");
                Chk("高度", F(after.Height), F(5.5));
                Chk("高度起点", after.HeightFrom, "当前层");
                Chk("退刀类型", after.RetractType, "线性");
                Chk("退刀线性长度", F(after.RetractLength), F(3.5));
                Chk("安全距离", F(after.SafeClearance), F(11));
            }

            log("=== 4) 刀路重新生成检查 ===");
            double len = double.NaN;
            try { len = op.GetToolpathLength(); } catch { }
            bool lenOk = !double.IsNaN(len) && len > 0;
            log($"  刀轨长度={F(len)} {Mark(lenOk)}");
            allOk &= lenOk;

            log("RESULT: " + (allOk ? "PASS" : "FAIL"));
            s.Parts.SaveAll(out _, out _);
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
            log("RESULT: FAIL");
        }
    }

    /// <summary>
    /// 分层探针（--probe-layers &lt;副本.prt&gt;）：
    /// ① 绝对模式只切一层：UI 的 GetSettings 对 Z 列表取最高一个值（反射设置 _txtZValues 验证）；
    /// ② 平面铣顶面/底面分层：设顶面（边界集 Plane=UserDefined）+ 底面（Geometry.FloorPlane）
    ///    后生成刀路，统计刀轨里不同的 Z 层数（&gt;1 才算能分层）。
    /// </summary>
    public static void ProbeLayers(string? partPath)
    {
        Action<string> log = Console.WriteLine;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath)) { log("用法: TRT.exe --probe-layers <副本.prt>"); return; }
            partPath = partPath!.Trim('"');
            bool allOk = true;

            // ---------- ① 绝对模式只切一层（UI 层行为）----------
            log("=== ① 绝对模式只切一层（UI GetSettings）===");
            try
            {
                var w = new OperationWindow();
                var fld = typeof(OperationWindow).GetField("_txtZValues",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var cmb = typeof(OperationWindow).GetField("_cmbZMode",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                (fld?.GetValue(w) as TextBox)!.Text = "55, 0";
                (cmb?.GetValue(w) as ComboBox)?.SelectedIndex = 0;   // 绝对
                ToolpathSettings st = w.GetSettings();
                string zv = st.ZValues;
                bool ok = zv.Trim() == "55";
                log($"  Z 列表填 \"55, 0\" → GetSettings().ZValues = \"{zv}\"（预期 \"55\"）{Mark(ok)}");
                allOk &= ok;
                w.Dispose();
            }
            catch (Exception ex)
            {
                Exception actual = ex.InnerException ?? ex;
                log("  [失败] UI 绝对模式检查异常: " + actual.GetType().Name + ": " + actual.Message);
                allOk = false;
            }

            // ---------- ② 平面铣 顶面/底面 → 分层 ----------
            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;
            Part part = OpenOrGet(s, partPath);
            s.Parts.SetWork(part);
            CAMSetup? setup = part.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); log("RESULT: FAIL"); return; }

            if (!TryFindEdgeFaceTags(part, out Tag edgeTag, out _)
                || !TryFindTopBottomFaces(part, out Tag topFace, out Tag bottomFace))
            {
                log("[失败] 没找到边/顶面/底面");
                log("RESULT: FAIL");
                return;
            }
            log($"=== ② 平面铣 顶面/底面分层 ===\n  顶面 tag=#{Convert.ToInt32(topFace)}  底面 tag=#{Convert.ToInt32(bottomFace)}");

            var st2 = Base("TRT_LAYER_TEST", "平面铣");
            st2.CutPattern = "轮廓";
            st2.DepthPerCut = 2m;              // 恒定每刀深度
            st2.CutDepthType = "恒定";
            string layerSide = Environment.GetEnvironmentVariable("TRT_LAYER_SIDE") ?? "";
            if (!string.IsNullOrWhiteSpace(layerSide)) st2.ToolSide = layerSide;
            string layerDepth = Environment.GetEnvironmentVariable("TRT_LAYER_DEPTH") ?? "";
            if (decimal.TryParse(layerDepth, out decimal pd) && pd > 0) st2.DepthPerCut = pd;
            string layerStep = Environment.GetEnvironmentVariable("TRT_LAYER_STEP") ?? "";
            if (layerStep == "percent") st2.StepoverType = "刀具百分比";
            log($"  刀具侧={st2.ToolSide}，每刀深度={st2.DepthPerCut}mm，步距类型={st2.StepoverType}");
            bool created = OpCreate.OnPart(s, part, "mill_planar", "PLANAR_MILL", "TRT_LAYER_TEST", "D12",
                st2, default, log, boundaryTags: new[] { edgeTag }, floorTag: bottomFace, topTag: topFace);
            if (!created)
            {
                log("[失败] 创建平面铣失败: " + OpCreate.LastFailure);
                log("RESULT: FAIL");
                return;
            }
            CamOperation op = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                .First(x => x.Name.StartsWith("TRT_LAYER_TEST", StringComparison.OrdinalIgnoreCase));

            // 读回两个平面，确认不重合
            object? b = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op);
            try
            {
                var pb = (PlanarMillingBuilder)b;
                double? floorZ = pb.Geometry.FloorPlane != null ? PlaneZ(pb.Geometry.FloorPlane) : null;
                BoundarySet bs = pb.PartBoundary.BoundaryList.FindItem(0);
                double? topZ = bs?.Plane != null ? PlaneZ(bs.Plane) : null;
                log($"  读回: FloorPlane Z={F(floorZ ?? double.NaN)}；边界集 PlaneType={bs?.PlaneType}，Plane Z={F(topZ ?? double.NaN)}");
                // 判据以“实际刀轨层数”为主：NX 2606 提交后会把边界集的 Plane 规范化（PlaneType 可能变 Automatic、
                // Plane 的 Z 也可能读回底面 Z），读回值不可靠——实测同一环境有时读回 100、有时读回 0，
                // 但两种情况下生成刀轨都是多层。Plane 读回只作参考记录。
                log($"  （参考）顶/底面读回 PlaneType={bs?.PlaneType}，Plane Z={F(topZ ?? double.NaN)} vs 底面 Z={F(floorZ ?? double.NaN)}");
            }
            catch (Exception ex)
            {
                Exception actual = ex.InnerException ?? ex;
                log("  [警告] 读回平面异常: " + actual.GetType().Name + ": " + actual.Message);
                allOk = false;
            }
            finally
            {
                try { b?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b, null); } catch { }
            }

            int layers = CountPathLayers(op, log);
            bool multiOk = layers > 1;
            log($"  刀轨 Z 层数={layers}（>1 才算能分层）{Mark(multiOk)}");
            allOk &= multiOk;

            // ---------- ③ 保存 → 关闭 → 重开 → 再生成：层数是否仍然 >1 ----------
            log("=== ③ 保存/关闭/重开 → 再生成（层数是否仍 >1）===");
            s.Parts.SaveAll(out _, out _);
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
            Part reopened = (Part)s.Parts.OpenBaseDisplay(partPath, out _);
            s.Parts.SetWork(reopened);
            CAMSetup? setup2 = reopened.CAMSetup;
            CamOperation? op2 = setup2?.CAMOperationCollection.ToArray().OfType<CamOperation>()
                .FirstOrDefault(x => x.Name.StartsWith("TRT_LAYER_TEST", StringComparison.OrdinalIgnoreCase));
            if (op2 == null)
            {
                log("  [失败] 重开后找不到 TRT_LAYER_TEST 工序");
                allOk = false;
            }
            else
            {
                object? b2 = setup2!.CAMOperationCollection.CreatePlanarMillingBuilder(op2);
                try
                {
                    var pb2 = (PlanarMillingBuilder)b2;
                    double? floorZ2 = pb2.Geometry.FloorPlane != null ? PlaneZ(pb2.Geometry.FloorPlane) : null;
                    BoundarySet bs2 = pb2.PartBoundary.BoundaryList.FindItem(0);
                    double? topZ2 = bs2?.Plane != null ? PlaneZ(bs2.Plane) : null;
                    log($"  重开读回: FloorPlane Z={F(floorZ2 ?? double.NaN)}；边界集 PlaneType={bs2?.PlaneType}，Plane Z={F(topZ2 ?? double.NaN)}");
                }
                catch (Exception ex)
                {
                    Exception actual = ex.InnerException ?? ex;
                    log("  [警告] 重开读回平面异常: " + actual.GetType().Name + ": " + actual.Message);
                }
                finally
                {
                    try { b2?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b2, null); } catch { }
                }
                try { setup2.GenerateToolPath(new NXOpen.CAM.CAMObject[] { op2 }); }
                catch (Exception ex)
                {
                    Exception actual = ex.InnerException ?? ex;
                    log("  [警告] 重开后再生成失败: " + actual.GetType().Name + ": " + actual.Message);
                }
                int layers2 = CountPathLayers(op2, log);
                bool multiOk2 = layers2 > 1;
                log($"  重开后刀轨 Z 层数={layers2}（>1 才算分层仍生效）{Mark(multiOk2)}");
                allOk &= multiOk2;
            }

            log("RESULT: " + (allOk ? "PASS" : "FAIL"));
            s.Parts.SaveAll(out _, out _);
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
            log("RESULT: FAIL");
        }
    }

    private static double? PlaneZ(Plane plane)
    {
        try
        {
            var pt = plane.Origin;
            return new Point3d(pt.X, pt.Y, pt.Z).Z;
        }
        catch { return null; }
    }

    /// <summary>
    /// 增量 Z 终止 + 上下分层探针（--probe-zterm &lt;副本.prt&gt;）：
    /// 全功能加工增量模式写 TRT_Z_TERM → UDOP 把增量展开成绝对层（起始→终止；起始&gt;终止向下，反之向上；
    /// 末层压到终止 Z；Z 保留 3 位小数）。
    /// 校验：① 属性读回；② UDOP 日志出现展开后的层列表；③ 生成后刀轨里出现全部期望层 Z。
    /// </summary>
    public static void ProbeZTerm(string? partPath)
    {
        var report = new List<string>();
        Action<string> log = s => { Console.WriteLine(s); report.Add(s); };
        string? reportPath = null;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath)) { log("用法: TRT.exe --probe-zterm <副本.prt>"); return; }
            partPath = partPath!.Trim('"');
            if (string.Equals(IOPath.GetFileName(partPath), "Test1_ui.prt", StringComparison.OrdinalIgnoreCase))
            {
                log("[失败] 请使用测试副本（不要直接对 Test1_ui.prt 运行；本命令会保存/关闭部件）。");
                return;
            }
            reportPath = IOPath.Combine(IOPath.GetDirectoryName(partPath) ?? ".", "ztermtest_result.txt");
            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;
            Part part = OpenOrGet(s, partPath);
            s.Parts.SetWork(part);
            CAMSetup? setup = part.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); log("RESULT: FAIL"); return; }
            if (!TryFindEdgeFaceTags(part, out Tag edgeTag, out _))
            { log("[失败] 没找到可用边"); log("RESULT: FAIL"); return; }

            string udopDir = IOPath.GetDirectoryName(Environment.GetEnvironmentVariable("TRT_UDOP") ?? "");
            string udopLog = IOPath.Combine(string.IsNullOrEmpty(udopDir) ? "." : udopDir, "TRT_UdopTest.log");

            bool allOk = true;
            var cases = new (string name, decimal z0, string zTerm, decimal step, double[] expect)[]
            {
                ("向下", 10m, "0", 3m, new[] { 10.0, 6.667, 3.334, 0.0 }),
                ("向上", 0m, "10", 3m, new[] { 0.0, 3.333, 6.666, 10.0 }),
            };
            foreach (var c in cases)
            {
                log($"=== 增量 Z 终止（{c.name}）：起始={F((double)c.z0)} 终止={c.zTerm} 每层深度={F((double)c.step)} ===");
                long logBefore = File.Exists(udopLog) ? new FileInfo(udopLog).Length : 0;

                var st = Base("TRT_ZTERM_" + c.name, "全功能加工");
                st.ZMode = "增量";
                st.Z0 = c.z0;
                st.ZTerm = c.zTerm;
                st.ZStep = c.step;
                st.ZCount = 1;
                st.CutPattern = "轮廓";
                bool ok = OpCreate.OnPart(s, part, "TRT", "FULL-FEATURED_MACHINING", st.OperationName, "D12",
                    st, default, log, skipGenerate: false, trajectoryTags: new[] { edgeTag, edgeTag });
                if (!ok) { log($"  [失败] 创建工序失败: {OpCreate.LastFailure}"); allOk = false; continue; }
                CamOperation op = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                    .First(x => x.Name.StartsWith(st.OperationName, StringComparison.OrdinalIgnoreCase));

                string zMode = "", zTerm = "";
                double z0 = double.NaN, zStep = double.NaN;
                try { zMode = op.GetStringAttribute("TRT_Z_MODE") ?? ""; } catch { }
                try { z0 = op.GetRealAttribute("TRT_Z0"); } catch { }
                try { zStep = op.GetRealAttribute("TRT_ZSTEP"); } catch { }
                try { zTerm = op.GetStringAttribute("TRT_Z_TERM") ?? ""; } catch { }
                bool attrOk = zMode == "INC"
                    && Math.Abs(z0 - (double)c.z0) < 1e-6
                    && Math.Abs(zStep - (double)c.step) < 1e-6
                    && zTerm.Trim() == c.zTerm;
                log($"  属性读回: TRT_Z_MODE={zMode} TRT_Z0={F(z0)} TRT_Z_TERM='{zTerm}' TRT_ZSTEP={F(zStep)} {Mark(attrOk)}");
                allOk &= attrOk;

                List<double> pathZ = CollectPathZ(op, log);
                bool missing = false;
                foreach (double ez in c.expect)
                {
                    bool has = pathZ.Any(z => Math.Abs(z - ez) < 5e-4);
                    if (!has) missing = true;
                    log($"    层 Z {F(ez)}: {(has ? "有" : "缺")}");
                }
                log($"  刀轨层 Z 齐全: {Mark(!missing)}");
                allOk &= !missing;

                string tail = ReadLogTail(udopLog, logBefore);
                string expectList = string.Join(",", c.expect.Select(z => z.ToString("0.###", CultureInfo.InvariantCulture)));
                bool logOk = tail.Contains("增量分层(起始→终止)") && tail.Contains(expectList);
                log($"  UDOP 日志: 「增量分层(起始→终止)」+ 层列表 [{expectList}] {Mark(logOk)}");
                allOk &= logOk;
            }

            log("RESULT: " + (allOk ? "PASS" : "FAIL"));
            s.Parts.SaveAll(out _, out _);
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
            log("RESULT: FAIL");
        }
        finally
        {
            if (!string.IsNullOrEmpty(reportPath))
            {
                try { File.WriteAllText(reportPath!, string.Join(Environment.NewLine, report), new UTF8Encoding(false)); } catch { }
            }
        }
    }

    /// <summary>收集刀轨里所有运动终点的 Z（去重、3 位小数）</summary>
    private static List<double> CollectPathZ(CamOperation op, Action<string> log)
    {
        var zs = new SortedSet<double>();
        try
        {
            NXOpen.CAM.Path? path = op.GetPath();
            if (path == null) { log("  [警告] 刀轨为空"); return new List<double>(); }
            NXOpen.CAM.PathEvent? ev = path.GetFirstEvent();
            int n = 0;
            while (ev != null && n < 200000)
            {
                n++;
                try
                {
                    NXOpen.CAM.PathLinearMotion? lm = path.GetLinearMotion(ev);
                    if (lm != null) zs.Add(Math.Round(lm.EndPoint.Z, 3));
                    else
                    {
                        NXOpen.CAM.PathCircularMotion? cm = path.GetCircularMotion(ev);
                        if (cm != null) zs.Add(Math.Round(cm.EndPoint.Z, 3));
                    }
                }
                catch { }
                try { ev = ev.GetNext(); } catch { ev = null; }
            }
            double len = 0;
            try { len = op.GetToolpathLength(); } catch { }
            log($"  刀轨长度={F(len)}；不同 Z 数={zs.Count}（{string.Join(", ", zs.Take(14))}）");
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("  [警告] 读刀轨事件失败: " + actual.GetType().Name + ": " + actual.Message);
        }
        return new List<double>(zs);
    }

    /// <summary>只读日志文件从 offset 起的新增部分</summary>
    private static string ReadLogTail(string path, long offset)
    {
        try
        {
            if (!File.Exists(path)) return "";
            var fi = new FileInfo(path);
            using var fs = fi.OpenRead();
            fs.Seek(Math.Min(offset, fi.Length), SeekOrigin.Begin);
            using var sr = new StreamReader(fs, Encoding.UTF8, true);
            return sr.ReadToEnd();
        }
        catch { return ""; }
    }

    /// <summary>找部件里最高和最低的面（用于顶面/底面）</summary>
    private static bool TryFindTopBottomFaces(Part w, out Tag topTag, out Tag bottomTag)
    {
        topTag = default;
        bottomTag = default;
        double topZ = double.MinValue, botZ = double.MaxValue;
        NXOpen.UF.UFSession? uf = NxRemoting.Uf;
        if (uf == null) return false;
        try
        {
            foreach (TaggedObject bo in w.Bodies.ToArray())
            {
                if (bo is not Body b) continue;
                foreach (Face f in b.GetFaces())
                {
                    try
                    {
                        double[] pt = new double[3], dir = new double[3], box = new double[6];
                        uf.Modl.AskFaceData(f.Tag, out int ft, pt, dir, box,
                            out double radius, out double radData, out int normDir);
                        if (pt[2] > topZ) { topZ = pt[2]; topTag = f.Tag; }
                        if (pt[2] < botZ) { botZ = pt[2]; bottomTag = f.Tag; }
                    }
                    catch { }
                }
            }
        }
        catch { }
        bool ok = Convert.ToInt32(topTag) != 0 && Convert.ToInt32(bottomTag) != 0 && topZ - botZ > 1e-6;
        if (ok) Console.WriteLine($"  找到顶面 Z={topZ} / 底面 Z={botZ}");
        return ok;
    }

    /// <summary>统计刀轨里不同的 Z（=层数）</summary>
    private static int CountPathLayers(CamOperation op, Action<string> log)
    {
        try
        {
            NXOpen.CAM.Path? path = op.GetPath();
            if (path == null) { log("  [警告] 刀轨为空"); return -1; }
            var zCount = new Dictionary<double, int>();
            NXOpen.CAM.PathEvent? ev = path.GetFirstEvent();
            int n = 0;
            while (ev != null && n < 200000)
            {
                n++;
                try
                {
                    NXOpen.CAM.PathLinearMotion? lm = path.GetLinearMotion(ev);
                    if (lm != null)
                    {
                        double z = Math.Round(lm.EndPoint.Z, 3);
                        int c; zCount.TryGetValue(z, out c); zCount[z] = c + 1;
                    }
                    else
                    {
                        NXOpen.CAM.PathCircularMotion? cm = path.GetCircularMotion(ev);
                        if (cm != null)
                        {
                            double z = Math.Round(cm.EndPoint.Z, 3);
                            int c; zCount.TryGetValue(z, out c); zCount[z] = c + 1;
                        }
                    }
                }
                catch { }
                try { ev = ev.GetNext(); } catch { ev = null; }
            }
            double len = 0;
            try { len = op.GetToolpathLength(); } catch { }
            string dist = string.Join(", ", zCount.OrderByDescending(kv => kv.Value).Take(8)
                .Select(kv => $"{kv.Key}:{kv.Value}"));
            log($"  刀轨长度={F(len)}；事件数={n}；不同 Z 数={zCount.Count}"
                + (zCount.Count > 0 ? $"（Z {zCount.Keys.Min()} .. {zCount.Keys.Max()}；Top: {dist}）" : ""));
            return zCount.Count;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("  [警告] 读刀轨事件失败: " + actual.GetType().Name + ": " + actual.Message);
            return -1;
        }
    }

    /// <summary>取面数据点 Z（AskFaceData）</summary>
    private static double GetFaceZ(Tag faceTag)
    {
        try
        {
            NXOpen.UF.UFSession? uf = NxRemoting.Uf;
            if (uf == null) return double.NaN;
            double[] pt = new double[3], dir = new double[3], box = new double[6];
            uf.Modl.AskFaceData(faceTag, out int ft, pt, dir, box, out double r, out double rd, out int nd);
            return pt[2];
        }
        catch { return double.NaN; }
    }

    /// <summary>
    /// 测量平面铣刀轨相对边界边线的水平偏移：
    /// 取刀轨最低 Z 层（切削层）的点，求到边线（离散折线）的最小水平距离中位数，
    /// 并用叉积统计点位于边前进方向的左侧/右侧数量。
    /// 对中（开）≈0mm；左侧/右侧相切 ≈ 刀具半径 6mm（D12）。
    /// </summary>
    private static bool MeasureToolSideOffset(CamOperation op, Tag edgeTag, double floorZ,
        out double median, out int leftCnt, out int rightCnt)
    {
        median = -1; leftCnt = 0; rightCnt = 0;
        try
        {
            NXOpen.UF.UFSession? uf = NxRemoting.Uf;
            if (uf == null) return false;
            int num = 0;
            double[]? epts = null;
            try { uf.Modl.AskCurvePoints(edgeTag, 0.05, 0.1, 0.0, out num, out epts); } catch { }
            if (epts == null || num < 2) return false;
            var edge = new List<(double x, double y)>();
            for (int k = 0; k < num; k++) edge.Add((epts[k * 3], epts[k * 3 + 1]));

            NXOpen.CAM.Path? path = op.GetPath();
            if (path == null) return false;
            var pts = new List<(double x, double y, double z)>();
            NXOpen.CAM.PathEvent? ev = path.GetFirstEvent();
            int guard = 0;
            while (ev != null && guard++ < 200000)
            {
                try
                {
                    NXOpen.CAM.PathLinearMotion? lm = path.GetLinearMotion(ev);
                    if (lm != null) pts.Add((lm.EndPoint.X, lm.EndPoint.Y, lm.EndPoint.Z));
                    else
                    {
                        NXOpen.CAM.PathCircularMotion? cm = path.GetCircularMotion(ev);
                        if (cm != null) pts.Add((cm.EndPoint.X, cm.EndPoint.Y, cm.EndPoint.Z));
                    }
                }
                catch { }
                try { ev = ev.GetNext(); } catch { ev = null; }
            }
            if (pts.Count == 0) return false;
            // 取刀轨里出现次数最多的 Z（=切削层），不要用 minZ（可能是零星快速/安全点）
            double cutZ = pts.GroupBy(p => Math.Round(p.z, 3))
                .OrderByDescending(g => g.Count()).First().Key;
            var cut = pts.Where(p => Math.Abs(p.z - cutZ) < 0.01).ToList();
            if (cut.Count == 0) return false;

            var dists = new List<double>();
            foreach (var q in cut)
            {
                double best = double.MaxValue;
                int bestSign = 0;
                for (int i = 0; i + 1 < edge.Count; i++)
                {
                    double ax = edge[i].x, ay = edge[i].y, bx = edge[i + 1].x, by = edge[i + 1].y;
                    double dx = bx - ax, dy = by - ay;
                    double len2 = dx * dx + dy * dy;
                    if (len2 < 1e-12) continue;
                    double t = ((q.x - ax) * dx + (q.y - ay) * dy) / len2;
                    t = Math.Max(0, Math.Min(1, t));
                    double px = ax + t * dx, py = ay + t * dy;
                    double d = Math.Sqrt((q.x - px) * (q.x - px) + (q.y - py) * (q.y - py));
                    if (d < best) { best = d; bestSign = dx * (q.y - ay) - dy * (q.x - ax) > 0 ? 1 : -1; }
                }
                if (best < double.MaxValue)
                {
                    dists.Add(best);
                    if (bestSign > 0) leftCnt++; else rightCnt++;
                }
            }
            if (dists.Count == 0) return false;
            dists.Sort();
            median = dists[dists.Count / 2];
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// 找最高/最低的**平面**面（按包围盒 Z）——径向探针要用顶面的平面边构成闭环。
    /// 原来的 TryFindTopBottomFaces 按 AskFaceData 的点取 Z，可能选中圆柱面（点恰好在高位）。
    /// </summary>
    private static bool TryFindPlanarTopBottomFaces(Part w, out Tag topTag, out Tag bottomTag)
    {
        topTag = default;
        bottomTag = default;
        double topZ = double.MinValue, botZ = double.MaxValue;
        NXOpen.UF.UFSession? uf = NxRemoting.Uf;
        if (uf == null) return false;
        try
        {
            foreach (TaggedObject bo in w.Bodies.ToArray())
            {
                if (bo is not Body b) continue;
                foreach (Face f in b.GetFaces())
                {
                    try
                    {
                        if (f.SolidFaceType != Face.FaceType.Planar) continue;
                        double[] pt = new double[3], dir = new double[3], box = new double[6];
                        uf.Modl.AskFaceData(f.Tag, out int ft, pt, dir, box,
                            out double radius, out double radData, out int normDir);
                        // 只认水平面（法向 |Z|≈1），竖直平面不能当底面
                        bool horizontal = Math.Abs(dir[2]) >= 0.9;
                        Console.WriteLine($"    [dbg] 平面 face #{Convert.ToInt32(f.Tag)} Z=[{F(box[2])},{F(box[5])}] 法向=({F(dir[0])},{F(dir[1])},{F(dir[2])}){(horizontal ? " 水平" : " 竖直-跳过")}");
                        if (!horizontal) continue;
                        if (box[5] > topZ) { topZ = box[5]; topTag = f.Tag; }
                        if (box[2] < botZ) { botZ = box[2]; bottomTag = f.Tag; }
                    }
                    catch { }
                }
            }
        }
        catch { }
        bool ok = Convert.ToInt32(topTag) != 0 && Convert.ToInt32(bottomTag) != 0 && topZ - botZ > 1e-6;
        if (ok) Console.WriteLine($"  找到平面顶面 Z={F(topZ)} / 平面底面 Z={F(botZ)}");
        return ok;
    }

    /// <summary>
    /// 取顶面的全部边，并按共享顶点串成有序闭环（用于平面铣轮廓边界 + 径向偏移参考线）。
    /// </summary>
    private static List<Edge> TopFaceEdgesInLoop(Part w, Tag topFaceTag)
    {
        var edges = new List<Edge>();
        try
        {
            foreach (TaggedObject bo in w.Bodies.ToArray())
            {
                if (bo is not Body b) continue;
                foreach (Face f in b.GetFaces())
                {
                    if (Convert.ToInt32(f.Tag) != Convert.ToInt32(topFaceTag)) continue;
                    Edge[] fe = f.GetEdges();
                    Console.WriteLine($"    [dbg] 顶面 face #{Convert.ToInt32(f.Tag)} 类型={f.SolidFaceType} 边数={fe.Length}");
                    edges.AddRange(fe);
                }
            }
        }
        catch (Exception ex) { Console.WriteLine("    [dbg] 收集边异常: " + ex.Message); }
        if (edges.Count <= 2) return edges;

        // 按端点坐标串成闭环
        static string Key(Point3d p) =>
            Math.Round(p.X, 4).ToString("F4", CultureInfo.InvariantCulture) + "_" +
            Math.Round(p.Y, 4).ToString("F4", CultureInfo.InvariantCulture) + "_" +
            Math.Round(p.Z, 4).ToString("F4", CultureInfo.InvariantCulture);

        var vmap = new Dictionary<string, Edge>();
        foreach (Edge e in edges)
        {
            try
            {
                e.GetVertices(out Point3d v1, out Point3d v2);
                string k1 = Key(v1);
                if (!vmap.ContainsKey(k1)) vmap[k1] = e;
            }
            catch { }
        }
        var ordered = new List<Edge>();
        var used = new HashSet<int>();
        Edge? start = edges[0];
        ordered.Add(start);
        used.Add(Convert.ToInt32(start.Tag));
        Point3d curEnd;
        try { start.GetVertices(out _, out curEnd); } catch { return ordered; }
        string curKey = Key(curEnd);
        for (int step = 0; step < edges.Count; step++)
        {
            if (!vmap.TryGetValue(curKey, out Edge? next) || used.Contains(Convert.ToInt32(next.Tag))) break;
            ordered.Add(next);
            used.Add(Convert.ToInt32(next.Tag));
            try
            {
                next.GetVertices(out Point3d a, out Point3d b);
                string ka = Key(a), kb = Key(b);
                curKey = ka == curKey ? kb : ka;
            }
            catch { break; }
        }
        return ordered;
    }

    /// <summary>把边离散成折线点（XY）</summary>
    private static List<(double x, double y)> SampleEdgesPolyline(List<Edge> edges)
    {
        var poly = new List<(double, double)>();
        NXOpen.UF.UFSession? uf = NxRemoting.Uf;
        foreach (Edge e in edges)
        {
            double[]? pts = null;
            int num = 0;
            try { uf?.Modl.AskCurvePoints(e.Tag, 0.05, 0.1, 0.0, out num, out pts); } catch { }
            if (pts == null) continue;
            for (int k = 0; k < num; k++) poly.Add((pts[k * 3], pts[k * 3 + 1]));
        }
        return poly;
    }

    /// <summary>把刀轨里的切削运动按链分组：连续 Cut/FirstCut 算一条链，中间被非切削运动断开</summary>
    private sealed class ChainInfo
    {
        public int Motions;
        public List<(double x, double y)> Points = new List<(double, double)>();
        public List<double> Zs = new List<double>();
    }

    /// <summary>
    /// 统计刀轨里的运动：按 MotionType 分类，并取出所有运动终点（保持顺序）。
    /// 用 path.IsToolpathEventAMotion 拿运动类型（PathLinearMotion.MotionType 在 Remoting 下不可靠）。
    /// </summary>
    private static List<(NXOpen.CAM.CamPathMotionType type, double x, double y, double z)> ReadMotions(
        CamOperation op, Action<string> log)
    {
        var list = new List<(NXOpen.CAM.CamPathMotionType, double, double, double)>();
        try
        {
            NXOpen.CAM.Path? path = op.GetPath();
            if (path == null) { log("  [警告] 刀轨为空"); return list; }
            NXOpen.CAM.PathEvent? ev = path.GetFirstEvent();
            int guard = 0;
            while (ev != null && guard++ < 400000)
            {
                bool isMotion = false;
                NXOpen.CAM.CamPathMotionType mt = NXOpen.CAM.CamPathMotionType.Undefined;
                try { isMotion = path.IsToolpathEventAMotion(ev, out mt, out _); } catch { }
                if (isMotion)
                {
                    Point3d? ep = null;
                    try { NXOpen.CAM.PathLinearMotion? lm = path.GetLinearMotion(ev); if (lm != null) ep = lm.EndPoint; } catch { }
                    if (!ep.HasValue)
                    {
                        try { NXOpen.CAM.PathCircularMotion? cm = path.GetCircularMotion(ev); if (cm != null) ep = cm.EndPoint; } catch { }
                    }
                    if (!ep.HasValue)
                    {
                        try { NXOpen.CAM.PathHelixMotion? hm = path.GetHelixMotion(ev); if (hm != null) ep = hm.EndPoint; } catch { }
                    }
                    if (ep.HasValue) list.Add((mt, ep.Value.X, ep.Value.Y, ep.Value.Z));
                    else list.Add((mt, double.NaN, double.NaN, double.NaN));
                }
                try { ev = ev.GetNext(); } catch { ev = null; }
            }
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("  [警告] 读刀轨运动失败: " + actual.GetType().Name + ": " + actual.Message);
        }
        return list;
    }

    /// <summary>
    /// 把运动序列按「连续切削」切成一条条链（=一条轮廓环），
    /// 返回每条链：运动数、切削运动数、相对参考折线的中位径向偏移。
    /// </summary>
    private static List<(int motions, int cuts, double offset, double z, double radius, double len)> SplitCutChains(
        List<(NXOpen.CAM.CamPathMotionType type, double x, double y, double z)> motions,
        List<(double x, double y)> poly)
    {
        var chains = new List<(int, int, double, double, double, double)>();
        // 边界折线的形心（圆形边界时就是圆心），用来量每条链的半径从而判断偏置方向
        double cx = 0, cy = 0;
        if (poly.Count > 0)
        {
            foreach (var p in poly) { cx += p.x; cy += p.y; }
            cx /= poly.Count; cy /= poly.Count;
        }
        int idx = 0;
        while (idx < motions.Count)
        {
            var t = motions[idx].type;
            bool isCut = t == NXOpen.CAM.CamPathMotionType.Cut || t == NXOpen.CAM.CamPathMotionType.FirstCut;
            if (!isCut) { idx++; continue; }
            // 找到这一段连续切削的结束
            int end = idx;
            while (end + 1 < motions.Count)
            {
                var nt = motions[end + 1].type;
                if (nt == NXOpen.CAM.CamPathMotionType.Cut || nt == NXOpen.CAM.CamPathMotionType.FirstCut) end++;
                else break;
            }
            var seg = motions.Skip(idx).Take(end - idx + 1).ToList();
            int cuts = seg.Count(m => m.type == NXOpen.CAM.CamPathMotionType.Cut || m.type == NXOpen.CAM.CamPathMotionType.FirstCut);
            var segPts = seg.Where(m => !double.IsNaN(m.x)).Select(m => (m.x, m.y)).ToList();
            double off = MedianOffsetToPolyline(segPts, poly);
            double z = seg.Count > 0 && !double.IsNaN(seg[0].z) ? seg[0].z : double.NaN;
            double radius = double.NaN, len = double.NaN;
            if (segPts.Count > 0)
            {
                var radii = segPts.Select(p => Math.Sqrt((p.x - cx) * (p.x - cx) + (p.y - cy) * (p.y - cy))).OrderBy(v => v).ToList();
                radius = radii[radii.Count / 2];
                double acc = 0;
                for (int i = 0; i + 1 < segPts.Count; i++)
                {
                    double ddx = segPts[i + 1].x - segPts[i].x, ddy = segPts[i + 1].y - segPts[i].y;
                    acc += Math.Sqrt(ddx * ddx + ddy * ddy);
                }
                len = acc;
            }
            chains.Add((seg.Count, cuts, off, z, radius, len));
            idx = end + 1;
        }
        return chains;
    }

    /// <summary>点到折线的最小距离（中位数）——用来量各条切削链相对边界边的径向偏移</summary>
    private static double MedianOffsetToPolyline(List<(double x, double y)> pts, List<(double x, double y)> poly)
    {
        if (pts.Count == 0 || poly.Count < 2) return double.NaN;
        var dists = new List<double>();
        foreach (var q in pts)
        {
            double best = double.MaxValue;
            for (int i = 0; i + 1 < poly.Count; i++)
            {
                double ax = poly[i].x, ay = poly[i].y, bx = poly[i + 1].x, by = poly[i + 1].y;
                double dx = bx - ax, dy = by - ay;
                double len2 = dx * dx + dy * dy;
                if (len2 < 1e-12) continue;
                double t = ((q.x - ax) * dx + (q.y - ay) * dy) / len2;
                t = Math.Max(0, Math.Min(1, t));
                double px = ax + t * dx, py = ay + t * dy;
                double d = Math.Sqrt((q.x - px) * (q.x - px) + (q.y - py) * (q.y - py));
                if (d < best) best = d;
            }
            if (best < double.MaxValue) dists.Add(best);
        }
        if (dists.Count == 0) return double.NaN;
        dists.Sort();
        return dists[dists.Count / 2];
    }

    /// <summary>
    /// 反射写属性：属性本身可写则直接写；若是 builder（含 Value 子属性）则写 Value。
    /// 全部异常都吃掉并记录，避免一个用例失败连带整轮探针中断。
    /// </summary>
    private static void TrySet(object target, string propName, object value, Action<string> log, string tag)
    {
        try
        {
            PropertyInfo? pi = target.GetType().GetProperty(propName);
            if (pi == null) { log($"    [{tag}] 找不到属性 {propName}"); return; }
            if (pi.CanWrite)
            {
                pi.SetValue(target, value);
                log($"    [{tag}] {propName} = {value} (直接写入)");
                return;
            }
            object? inner = pi.GetValue(target);
            if (inner == null) { log($"    [{tag}] {propName} 为 null"); return; }
            PropertyInfo? vp = inner.GetType().GetProperty("Value");
            if (vp == null || !vp.CanWrite) { log($"    [{tag}] {propName} 无法写入（无 Value）"); return; }
            vp.SetValue(inner, value);
            log($"    [{tag}] {propName}.Value = {value}");
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"    [{tag}] {propName} 写入失败: {actual.GetType().Name}: {actual.Message}");
        }
    }

    /// <summary>
    /// 径向分层 / 附加刀路探针（--probe-radial &lt;副本.prt&gt;）：
    /// 判定 NX 平面铣「附加刀路」到底由哪套 API 驱动：
    ///   A 基线（不加附加刀路）
    ///   B PlanarMillingBuilder.AdditionalPasses = 2（Boundary Additional Passes）
    ///   C MultiplePasses（DoSidePasses / NumberOfSidePasses / SideIncrement=10）
    ///   D BndStepover.AdditionalPasses = 2（步距组里的附加刀路）
    /// 指标：切削链数（=轮廓环数）、每条链相对边界边的中位偏移、刀轨长度、Z 层数。
    /// </summary>
    public static void ProbeRadial(string? partPath)
    {
        var report = new List<string>();
        Action<string> log = s => { Console.WriteLine(s); report.Add(s); };
        string? reportPath = null;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath)) { log("用法: TRT.exe --probe-radial <副本.prt>"); return; }
            partPath = partPath!.Trim('"');
            if (string.Equals(IOPath.GetFileName(partPath), "Test1_ui.prt", StringComparison.OrdinalIgnoreCase))
            {
                log("[失败] 请使用测试副本（不要直接对 Test1_ui.prt 运行；本命令会保存/关闭部件）。");
                return;
            }
            reportPath = IOPath.Combine(IOPath.GetDirectoryName(partPath) ?? ".", "radialtest_result.txt");

            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;
            Part part = OpenOrGet(s, partPath);
            s.Parts.SetWork(part);
            CAMSetup? setup = part.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); log("RESULT: FAIL"); return; }
            if (!TryFindPlanarTopBottomFaces(part, out Tag topFace, out Tag bottomFace))
            { log("[失败] 没找到平面顶面/底面"); log("RESULT: FAIL"); return; }
            // 顶面可能是圆形（单条闭合边），也可能是多边面 → 取顶面全部边即可（NX 轮廓可闭合）
            List<Edge> loop = TopFaceEdgesInLoop(part, topFace);
            if (loop.Count < 1) { log("[失败] 顶面没有边，无法构成边界"); log("RESULT: FAIL"); return; }
            Tag[] boundaryTags = loop.Select(e => e.Tag).ToArray();
            log($"  顶面 tag=#{Convert.ToInt32(topFace)}  底面 tag=#{Convert.ToInt32(bottomFace)}  边界边数={loop.Count}");

            // 边界折线（用于量径向偏移）
            List<(double x, double y)> poly = SampleEdgesPolyline(loop);
            log($"  边界折线点数={poly.Count}");

            var cases = new (string name, Action<PlanarMillingBuilder> apply)[]
            {
                ("A 基线", pb => { }),
                ("B AdditionalPasses=2", pb => { pb.AdditionalPasses = 2; }),
                ("C MultiplePasses 侧向2道@10mm", pb =>
                {
                    object? mpObj = null;
                    try { mpObj = typeof(PlanarMillingBuilder).GetProperty("MultiplePasses")?.GetValue(pb); }
                    catch (Exception e) { log("    [C] 取 MultiplePasses 失败: " + e.Message); return; }
                    log("    [C] MultiplePasses = " + (mpObj == null ? "(null)" : mpObj.GetType().FullName));
                    if (mpObj == null) return;
                    TrySet(mpObj, "DoSidePasses", true, log, "C");
                    TrySet(mpObj, "NumberOfSidePasses", 2, log, "C");
                    TrySet(mpObj, "SideIncrement", 10.0, log, "C");
                }),
                ("D BndStepover.AdditionalPasses=2", pb => { pb.BndStepover.AdditionalPasses = 2; }),
                ("E AdditionalPasses=1", pb => { pb.AdditionalPasses = 1; }),
                ("F AdditionalPasses=2 + 步距20", pb =>
                {
                    pb.AdditionalPasses = 2;
                    TrySet(pb.BndStepover, "DistanceBuilder", 20.0, log, "F");
                }),
                ("G AdditionalPasses=3 步距10", pb => { pb.AdditionalPasses = 3; }),
                ("H AdditionalPasses=4 步距5", pb =>
                {
                    pb.AdditionalPasses = 4;
                    TrySet(pb.BndStepover, "DistanceBuilder", 5.0, log, "H");
                }),
                ("I AdditionalPasses=2 步距15", pb =>
                {
                    pb.AdditionalPasses = 2;
                    TrySet(pb.BndStepover, "DistanceBuilder", 15.0, log, "I");
                }),
            };

            var results = new List<(string name, double len, string offsets, string types)>();
            for (int ci = 0; ci < cases.Length; ci++)
            {
                var c = cases[ci];
                log($"=== 用例 {c.name} ===");

                // 每个用例单独建一个新工序：名字唯一，且用「前后差集」精确定位刚建出来的那个
                string opBaseName = "TRT_RADIAL_CASE" + (char)('A' + ci);
                var st = Base(opBaseName, "平面铣");
                st.CutPattern = "轮廓";
                st.ToolSide = "开";
                st.StepoverType = "恒定";
                st.Stepover = 10m;
                st.CutDepthType = "恒定";
                st.DepthPerCut = 1000m;      // 单层：只测径向，不测深度
                var namesBefore = new HashSet<string>(setup.CAMOperationCollection.ToArray()
                    .OfType<CamOperation>().Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
                bool made = OpCreate.OnPart(s, part, "mill_planar", "PLANAR_MILL", opBaseName, "D12",
                    st, default, log, skipGenerate: true, boundaryTags: boundaryTags, floorTag: bottomFace, topTag: topFace);
                if (!made)
                {
                    log("  [失败] 创建平面铣失败: " + OpCreate.LastFailure);
                    log("RESULT: FAIL");
                    return;
                }
                var newOps = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                    .Where(x => !namesBefore.Contains(x.Name)).ToList();
                if (newOps.Count != 1)
                {
                    log($"  [失败] 新建工序数量异常: {newOps.Count}（期望 1）");
                    log("RESULT: FAIL");
                    return;
                }
                string createdName = newOps[0].Name;
                log($"  新建工序: {createdName}");

                CamOperation op = newOps[0];
                object? b = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op);
                try
                {
                    var pb = (PlanarMillingBuilder)b!;
                    // 先清零所有候选旋钮，避免用例之间互相污染
                    try { pb.AdditionalPasses = 0; } catch { }
                    try { pb.BndStepover.AdditionalPasses = 0; } catch { }
                    try { pb.MultiplePasses.DoSidePasses = false; } catch { }
                    c.apply(pb);
                    pb.Commit();
                }
                catch (Exception ex)
                {
                    Exception actual = ex.InnerException ?? ex;
                    log("  [警告] 设置参数失败: " + actual.GetType().Name + ": " + actual.Message);
                }
                finally
                {
                    try { b?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b, null); } catch { }
                }

                op = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                    .FirstOrDefault(x => x.Name == createdName) ?? op;

                try { setup.GenerateToolPath(new NXOpen.CAM.CAMObject[] { op }); }
                catch (Exception ex)
                {
                    Exception actual = ex.InnerException ?? ex;
                    log("  [警告] 生成失败: " + actual.GetType().Name + ": " + actual.Message);
                }

                var motions = ReadMotions(op, log);
                double len = -1;
                try { len = op.GetToolpathLength(); } catch { }
                var typeCount = motions.GroupBy(m => m.type).OrderBy(g => g.Key.ToString())
                    .Select(g => $"{g.Key}={g.Count()}");
                List<(int motions, int cuts, double offset, double z, double radius, double len)> chains = SplitCutChains(motions, poly);
                int zs = motions.Where(m => !double.IsNaN(m.z)).Select(m => Math.Round(m.z, 3)).Distinct().Count();
                log($"  运动总数={motions.Count}  刀轨长度={F(len)}  Z 层数={zs}");
                log($"  运动类型分布: {string.Join(", ", typeCount)}");
                log($"  切削链数={chains.Count}（每条链 = 一圈轮廓）");
                for (int i = 0; i < chains.Count; i++)
                    log($"    链{i + 1}: 运动={chains[i].motions} 切削={chains[i].cuts} 中位径向偏移={F(chains[i].offset)}mm 半径={F(chains[i].radius)}mm 链长={F(chains[i].len)}mm Z={F(chains[i].z)}");
                string chainText = string.Join(" | ", chains.Select(c => $"R{F(c.radius)}/偏{F(c.offset)}mm×{c.cuts}"));
                results.Add((c.name, len, chainText, string.Join(", ", typeCount)));
            }

            log("=== 判定 ===");
            foreach (var r in results)
                log($"  {r.name}: 长度={F(r.len)} 各链偏移=[{r.offsets}] 类型={r.types}");
            log("  说明: 链数增加 = 径向多了一圈轮廓；偏移差 = 径向间距。");
            log("RESULT: PASS");
            s.Parts.SaveAll(out _, out _);
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
            log("RESULT: FAIL");
        }
        finally
        {
            if (!string.IsNullOrEmpty(reportPath))
            {
                try { File.WriteAllText(reportPath!, string.Join(Environment.NewLine, report), new UTF8Encoding(false)); } catch { }
            }
        }
    }

    /// <summary>
    /// 径向分层 / 附加刀路 —— 生产路径探针（--probe-radial-prod &lt;副本.prt&gt;）：
    ///   A 平面铣：OpCreate 写 PlanarMillingBuilder.AdditionalPasses → 读回 + 切削链数（1 → N+1）+ 径向间距
    ///   B 全功能加工：OpCreate 写 TRT_RADIAL_* 属性 → UDOP 读属性 → 引擎展开多道 → 属性读回 + 切削链数 + 间距
    /// 判据：切削链数 = 附加刀路数 + 1；相邻链径向间距 ≈ 步距（±0.3mm）。
    /// </summary>
    public static void ProbeRadialProd(string? partPath)
    {
        var report = new List<string>();
        Action<string> log = s => { Console.WriteLine(s); report.Add(s); };
        string? reportPath = null;
        try
        {
            if (string.IsNullOrWhiteSpace(partPath)) { log("用法: TRT.exe --probe-radial-prod <副本.prt>"); return; }
            partPath = partPath!.Trim('"');
            if (string.Equals(IOPath.GetFileName(partPath), "Test1_ui.prt", StringComparison.OrdinalIgnoreCase))
            {
                log("[失败] 请使用测试副本（不要直接对 Test1_ui.prt 运行；本命令会保存/关闭部件）。");
                return;
            }
            reportPath = IOPath.Combine(IOPath.GetDirectoryName(partPath) ?? ".", "radialprod_result.txt");

            NxRemoting.Connect(NxRemoting.DefaultPort, log);
            Session s = NxRemoting.Session!;
            Part part = OpenOrGet(s, partPath);
            s.Parts.SetWork(part);
            CAMSetup? setup = part.CAMSetup;
            if (setup == null) { log("[失败] 不是加工部件"); log("RESULT: FAIL"); return; }
            bool allOk = true;

            // ================= A 平面铣 =================
            log("=== A 平面铣：附加刀路（AdditionalPasses，径向间距=步距）===");
            if (!TryFindPlanarTopBottomFaces(part, out Tag topFace, out Tag bottomFace))
            { log("[失败] 没找到平面顶面/底面"); log("RESULT: FAIL"); return; }
            List<Edge> loop = TopFaceEdgesInLoop(part, topFace);
            if (loop.Count < 1) { log("[失败] 顶面没有边，无法构成边界"); log("RESULT: FAIL"); return; }
            Tag[] boundaryTags = loop.Select(e => e.Tag).ToArray();
            List<(double x, double y)> poly = SampleEdgesPolyline(loop);
            log($"  顶面 tag=#{Convert.ToInt32(topFace)} 底面 tag=#{Convert.ToInt32(bottomFace)} 边界边数={loop.Count} 折线点={poly.Count}");

            // A0 基线：0 道附加刀路
            var st0 = Base("TRT_RP_PLANAR_0", "平面铣");
            st0.CutPattern = "轮廓";
            st0.ToolSide = "开";
            st0.StepoverType = "恒定";
            st0.Stepover = 10m;
            st0.CutDepthType = "恒定";
            st0.DepthPerCut = 1000m;      // 单层：只测径向
            st0.RadialPassCount = 0;
            bool ok0 = OpCreate.OnPart(s, part, "mill_planar", "PLANAR_MILL", st0.OperationName, "D12",
                st0, default, log, skipGenerate: false, boundaryTags: boundaryTags, floorTag: bottomFace, topTag: topFace);
            if (!ok0)
            {
                log("  [失败] 基线平面铣创建失败: " + OpCreate.LastFailure);
                allOk = false;
            }
            else
            {
                var op0 = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                    .First(x => x.Name.StartsWith(st0.OperationName, StringComparison.OrdinalIgnoreCase));
                var chains0 = SplitCutChains(ReadMotions(op0, log), poly);
                double len0 = 0; try { len0 = op0.GetToolpathLength(); } catch { }
                log($"  基线（附加刀路 0 道）：切削链数={chains0.Count} 刀轨长度={F(len0)}");
                bool okc0 = chains0.Count == 1;
                log($"  基线链数 = 1 {Mark(okc0)}");
                allOk &= okc0;
            }

            // A1 附加刀路 2 道（步距 10）
            var st1 = Base("TRT_RP_PLANAR_2", "平面铣");
            st1.CutPattern = "轮廓";
            st1.ToolSide = "开";
            st1.StepoverType = "恒定";
            st1.Stepover = 10m;
            st1.CutDepthType = "恒定";
            st1.DepthPerCut = 1000m;
            st1.RadialPassCount = 2;
            bool ok1 = OpCreate.OnPart(s, part, "mill_planar", "PLANAR_MILL", st1.OperationName, "D12",
                st1, default, log, skipGenerate: false, boundaryTags: boundaryTags, floorTag: bottomFace, topTag: topFace);
            if (!ok1)
            {
                log("  [失败] 附加刀路平面铣创建失败: " + OpCreate.LastFailure);
                allOk = false;
            }
            else
            {
                var op1 = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                    .First(x => x.Name.StartsWith(st1.OperationName, StringComparison.OrdinalIgnoreCase));

                // 读回 AdditionalPasses
                int ap = -1;
                object? b = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op1);
                try
                {
                    if (b is PlanarMillingBuilder pmb) ap = pmb.AdditionalPasses;
                }
                catch (Exception ex) { log("  [警告] 读 AdditionalPasses 失败: " + ex.Message); }
                finally { try { b?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b, null); } catch { } }

                var chains1 = SplitCutChains(ReadMotions(op1, log), poly);
                double len1 = 0; try { len1 = op1.GetToolpathLength(); } catch { }
                var offs1 = chains1.Select(c => c.offset).OrderBy(v => v).ToList();
                log($"  附加刀路 2 道：AdditionalPasses 读回={ap} 切削链数={chains1.Count} 刀轨长度={F(len1)}");
                for (int i = 0; i < chains1.Count; i++)
                    log($"    链{i + 1}: 运动={chains1[i].motions} 切削={chains1[i].cuts} 径向偏移={F(chains1[i].offset)}mm 链长={F(chains1[i].len)}mm");

                bool okAp = ap == 2;
                bool okN = chains1.Count == 3;
                bool okStep = true;
                for (int i = 1; i < offs1.Count; i++)
                {
                    double diff = offs1[i] - offs1[i - 1];
                    if (Math.Abs(diff - 10.0) > 0.3) okStep = false;
                }
                log($"  AdditionalPasses=2 {Mark(okAp)}；切削链数=3 {Mark(okN)}；相邻链间距≈10mm {Mark(okStep)}");
                allOk &= okAp && okN && okStep;
            }

            // A2 步距=刀具百分比 + 附加刀路 + 多层（组合坑：PercentToolFlat 会把边界集顶面 Plane 重置回底面 → 只出一层）
            var st2 = Base("TRT_RP_PLANAR_PCT", "平面铣");
            st2.CutPattern = "轮廓";
            st2.ToolSide = "开";
            st2.StepoverType = "刀具百分比";
            st2.Stepover = 10m;
            st2.CutDepthType = "恒定";
            st2.DepthPerCut = 10m;       // 多层：顶面/底面之间约 10 层
            st2.RadialPassCount = 2;
            bool ok2 = OpCreate.OnPart(s, part, "mill_planar", "PLANAR_MILL", st2.OperationName, "D12",
                st2, default, log, skipGenerate: false, boundaryTags: boundaryTags, floorTag: bottomFace, topTag: topFace);
            if (!ok2)
            {
                log("  [失败] 刀具百分比步距 + 附加刀路 平面铣创建失败: " + OpCreate.LastFailure);
                allOk = false;
            }
            else
            {
                var op2 = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                    .First(x => x.Name.StartsWith(st2.OperationName, StringComparison.OrdinalIgnoreCase));
                var chains2 = SplitCutChains(ReadMotions(op2, log), poly);
                var zGroups = chains2.GroupBy(c => Math.Round(c.z, 3)).OrderBy(g => g.Key).ToList();
                double len2 = 0; try { len2 = op2.GetToolpathLength(); } catch { }
                log($"  步距=刀具百分比 + 附加刀路 2 道 + 每刀深度 10mm：Z 层数={zGroups.Count} 切削链总数={chains2.Count} 刀轨长度={F(len2)}");
                foreach (var g in zGroups.Take(3))
                    log($"    Z={g.Key} 的链数={g.Count()}");
                int ap2 = -1;
                object? b2 = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op2);
                try { if (b2 is PlanarMillingBuilder pmb2) ap2 = pmb2.AdditionalPasses; }
                catch { }
                finally { try { b2?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b2, null); } catch { } }

                bool okLayers = zGroups.Count > 1;                                   // 分层没被步距类型重置顶面
                bool okPerLayer = zGroups.All(g => g.Count() == 3);                  // 每层 3 条链（基准 + 2 条附加）
                bool okAp2 = ap2 == 2;
                log($"  AdditionalPasses=2 {Mark(okAp2)}；Z 层数>1 {Mark(okLayers)}（{zGroups.Count}）；每层链数=3 {Mark(okPerLayer)}");
                allOk &= okAp2 && okLayers && okPerLayer;
            }

            // ================= B 全功能加工 =================
            log("=== B 全功能加工：径向分层（TRT_RADIAL_* → 引擎展开多道）===");
            if (!TryFindEdgeFaceTags(part, out Tag edgeTag, out Tag _faceTag))
            {
                log("  [失败] 未找到可用的边 Tag，无法探针");
                allOk = false;
            }
            else
            {
                Edge? edgeObj = null;
                foreach (TaggedObject bo in part.Bodies.ToArray())
                {
                    if (bo is not Body bd) continue;
                    foreach (Edge e in bd.GetEdges())
                        if (Convert.ToInt32(e.Tag) == Convert.ToInt32(edgeTag)) { edgeObj = e; break; }
                    if (edgeObj != null) break;
                }
                List<(double x, double y)> polyEdge = edgeObj != null
                    ? SampleEdgesPolyline(new List<Edge> { edgeObj })
                    : new List<(double, double)>();

                var stu = Base("TRT_RP_USER", "全功能加工");
                stu.CutPattern = "轮廓";
                stu.ToolSide = "开";
                stu.RadialPassCount = 2;
                stu.RadialStep = 10m;
                stu.RadialDirection = "左";
                bool oku = OpCreate.OnPart(s, part, "TRT", "FULL-FEATURED_MACHINING", stu.OperationName, "D12",
                    stu, default, log, skipGenerate: false, trajectoryTags: new[] { edgeTag });
                if (!oku)
                {
                    log("  [失败] 全功能加工创建失败: " + OpCreate.LastFailure);
                    allOk = false;
                }
                else
                {
                    var opu = setup.CAMOperationCollection.ToArray().OfType<CamOperation>()
                        .First(x => x.Name.StartsWith(stu.OperationName, StringComparison.OrdinalIgnoreCase));

                    int rp = -1; double rs = double.NaN; string rd = "";
                    try { rp = opu.GetIntegerAttribute("TRT_RADIAL_PASSES"); } catch { }
                    try { rs = opu.GetRealAttribute("TRT_RADIAL_STEP"); } catch { }
                    try { rd = opu.GetStringAttribute("TRT_RADIAL_DIR") ?? ""; } catch { }

                    var chainsU = SplitCutChains(ReadMotions(opu, log), polyEdge);
                    double lenU = 0; try { lenU = opu.GetToolpathLength(); } catch { }
                    var offsU = chainsU.Select(c => c.offset).OrderBy(v => v).ToList();
                    log($"  属性读回：TRT_RADIAL_PASSES={rp} TRT_RADIAL_STEP={F(rs)} TRT_RADIAL_DIR={rd}");
                    log($"  切削链数={chainsU.Count} 刀轨长度={F(lenU)}");
                    for (int i = 0; i < chainsU.Count; i++)
                        log($"    链{i + 1}: 运动={chainsU[i].motions} 切削={chainsU[i].cuts} 径向偏移={F(chainsU[i].offset)}mm 链长={F(chainsU[i].len)}mm");

                    bool okP = rp == 2;
                    bool okS = Math.Abs(rs - 10.0) < 1e-6;
                    bool okD = rd == "左";
                    bool okN = chainsU.Count == 3;
                    bool okStep = true;
                    for (int i = 1; i < offsU.Count; i++)
                    {
                        double diff = offsU[i] - offsU[i - 1];
                        if (Math.Abs(diff - 10.0) > 0.3) okStep = false;
                    }
                    log($"  属性 PASSES=2 {Mark(okP)} STEP=10 {Mark(okS)} DIR=左 {Mark(okD)}；切削链数=3 {Mark(okN)}；相邻链间距≈10mm {Mark(okStep)}");
                    allOk &= okP && okS && okD && okN && okStep;
                }
            }

            log("RESULT: " + (allOk ? "PASS" : "FAIL"));
            s.Parts.SaveAll(out _, out _);
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log("[异常] " + actual.GetType().Name + ": " + actual.Message);
            log("RESULT: FAIL");
        }
        finally
        {
            if (!string.IsNullOrEmpty(reportPath))
            {
                try { File.WriteAllText(reportPath!, string.Join(Environment.NewLine, report), new UTF8Encoding(false)); } catch { }
            }
        }
    }

    private static string Mark(bool ok) => ok ? "OK" : "FAIL";
    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
