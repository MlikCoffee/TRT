using System;
using System.Globalization;
using NXOpen.CAM;

namespace TRT;

/// <summary>
/// 把 TRT 的 ToolpathSettings 非切削参数写入 NX 2606 原生铣削 builder。
/// 仅负责“在父 builder Commit 前设置嵌套的 NonCuttingBuilder”，不提交、不生成。
/// 覆盖平面铣（PlanarMillingBuilder）、型腔铣（CavityMillingBuilder）、
/// 等高轮廓铣（ZLevelMillingBuilder）；全功能加工 UDOP 不经过这里。
/// </summary>
internal static class NativeNonCutting
{
    /// <summary>从原生 builder 读回的非切削参数（用于“修改已有原生工序”）</summary>
    internal sealed class Values
    {
        public string ClosedType = "螺旋";
        public string OpenType = "圆弧";
        public string RetractType = "与进刀相同";
        public string FinalRetractType = "与退刀相同";
        public double HelixDiameter = 90; public string HelixDiameterUnit = "TOOL_PERCENT";
        public double RampAngle = 15;
        public double Height = 3; public string HeightFrom = "前一层";
        public double ArcRadius = 50; public string ArcRadiusUnit = "TOOL_PERCENT";
        public double ArcAngle = 90;
        public double LeadLength = 5; public string LeadLengthUnit = "MM";
        public double RetractLength = 5; public string RetractLengthUnit = "MM";
        public double RetractArcRadius = 50; public string RetractArcRadiusUnit = "TOOL_PERCENT";
        public double RetractArcAngle = 90;
        public double SafeClearance = 10;

        public ToolpathSettings ToSettings() => new ToolpathSettings
        {
            EngageClosed = ClosedType,
            EngageOpen = OpenType,
            RetractType = RetractType,
            RetractFinalType = FinalRetractType,
            EngageHelixDiameter = (decimal)HelixDiameter,
            EngageHelixDiameterUnit = HelixDiameterUnit,
            EngageRampAngle = (decimal)RampAngle,
            EngageHeight = (decimal)Height,
            EngageHeightFrom = HeightFrom,
            EngageArcRadius = (decimal)ArcRadius,
            EngageArcRadiusUnit = ArcRadiusUnit,
            EngageArcAngle = (decimal)ArcAngle,
            EngageLeadLength = (decimal)LeadLength,
            EngageLeadLengthUnit = LeadLengthUnit,
            RetractLength = (decimal)RetractLength,
            RetractLengthUnit = RetractLengthUnit,
            RetractArcRadius = (decimal)RetractArcRadius,
            RetractArcRadiusUnit = RetractArcRadiusUnit,
            RetractArcAngle = (decimal)RetractArcAngle,
            SafeClearance = (decimal)SafeClearance
        };
    }

    public static bool AppliesTo(object builder) =>
        builder is PlanarMillingBuilder or CavityMillingBuilder or ZLevelMillingBuilder;

    /// <summary>
    /// 从原生 builder 的 NonCuttingBuilder 读回当前非切削参数。
    /// 只读当前类型实际使用的字段（与 Apply 写入的字段对称）。
    /// </summary>
    public static Values? Read(object builder, Action<string>? log = null)
    {
        if (!AppliesTo(builder) || builder is not PlanarOperationBuilder planar)
            return null;
        try
        {
            NcmPlanarBuilder nc = planar.NonCuttingBuilder;
            NcmPlanarEngRetBuilder c = nc.EngageClosedAreaBuilder;
            NcmPlanarEngRetBuilder o = nc.EngageOpenAreaBuilder;
            NcmPlanarEngRetBuilder r = nc.RetractAreaBuilder;
            NcmPlanarEngRetBuilder f = nc.RetractFinalBuilder;

            var v = new Values();
            v.ClosedType = MapTypeToCn(c.EngRetType, closed: true);
            v.OpenType = MapTypeToCn(o.EngRetType, closed: false);
            v.RetractType = MapRetractToCn(r.EngRetType);
            v.FinalRetractType = f.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift ? "抬刀" : "与退刀相同";

            // 封闭侧：按当前类型读对应字段（与写入对称）
            if (c.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Helical)
            {
                v.HelixDiameter = c.DiameterBuilder.Value;
                v.HelixDiameterUnit = UnitToAttr(c.DiameterBuilder);
            }
            if (c.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Helical
                || c.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.RampOnShape)
            {
                v.RampAngle = c.RampAngle;
            }
            if (c.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Linear
                || c.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.LinearRelativeCut)
            {
                v.LeadLength = c.LengthBuilder.Value;
                v.LeadLengthUnit = UnitToAttr(c.LengthBuilder);
            }
            if (c.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Arc)
            {
                v.ArcRadius = c.RadiusBuilder.Value;
                v.ArcRadiusUnit = UnitToAttr(c.RadiusBuilder);
                v.ArcAngle = c.ArcAngle;
            }
            v.Height = c.HeightBuilder.Value;
            v.HeightFrom = c.HeightFrom == NcmPlanarEngRetBuilder.MeasureHeightFrom.CurrentLevel ? "当前层" : "前一层";

            // 开放侧：SameAsClosed 时 NX 用封闭侧的值，这里同样回填封闭侧，界面才一致
            bool openInherits = o.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.SameAsClosed;
            if (o.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Linear
                || o.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.LinearRelativeCut)
            {
                v.LeadLength = openInherits ? c.LengthBuilder.Value : o.LengthBuilder.Value;
                v.LeadLengthUnit = UnitToAttr(openInherits ? (InheritableDoubleBuilder)c.LengthBuilder : o.LengthBuilder);
            }
            if (o.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Arc)
            {
                v.ArcRadius = openInherits ? c.RadiusBuilder.Value : o.RadiusBuilder.Value;
                v.ArcRadiusUnit = UnitToAttr(openInherits ? (InheritableDoubleBuilder)c.RadiusBuilder : o.RadiusBuilder);
                v.ArcAngle = openInherits ? c.ArcAngle : o.ArcAngle;
            }
            if (o.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Helical)
            {
                v.HelixDiameter = openInherits ? c.DiameterBuilder.Value : o.DiameterBuilder.Value;
                v.HelixDiameterUnit = UnitToAttr(openInherits ? (InheritableDoubleBuilder)c.DiameterBuilder : o.DiameterBuilder);
            }

            // 退刀
            if (r.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Linear)
            {
                v.RetractLength = r.LengthBuilder.Value;
                v.RetractLengthUnit = UnitToAttr(r.LengthBuilder);
            }
            if (r.EngRetType == NcmPlanarEngRetBuilder.EngRetTypes.Arc)
            {
                v.RetractArcRadius = r.RadiusBuilder.Value;
                v.RetractArcRadiusUnit = UnitToAttr(r.RadiusBuilder);
                v.RetractArcAngle = r.ArcAngle;
            }

            v.SafeClearance = nc.ClearanceBuilder.SafeDistance;
            log?.Invoke($"  读回原生非切削: 封闭={v.ClosedType} 开放={v.OpenType} 退刀={v.RetractType}/{v.FinalRetractType}"
                + $"；高度={v.Height}mm/{v.HeightFrom}；安全距离={v.SafeClearance}mm");
            return v;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log?.Invoke("  [警告] 读回原生非切削参数失败: " + actual.GetType().Name + ": " + actual.Message);
            return null;
        }
    }

    private static string MapTypeToCn(NcmPlanarEngRetBuilder.EngRetTypes t, bool closed) => t switch
    {
        NcmPlanarEngRetBuilder.EngRetTypes.Helical => "螺旋",
        NcmPlanarEngRetBuilder.EngRetTypes.RampOnShape => "沿形状斜进刀",
        NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift => "插削",
        NcmPlanarEngRetBuilder.EngRetTypes.Linear => "线性",
        NcmPlanarEngRetBuilder.EngRetTypes.LinearRelativeCut => "线性-相对于切削",
        NcmPlanarEngRetBuilder.EngRetTypes.Arc => "圆弧",
        NcmPlanarEngRetBuilder.EngRetTypes.None => "无",
        NcmPlanarEngRetBuilder.EngRetTypes.SameAsClosed => closed ? "螺旋" : "与封闭区域相同",
        _ => closed ? "螺旋" : "圆弧"
    };

    private static string MapRetractToCn(NcmPlanarEngRetBuilder.EngRetTypes t) => t switch
    {
        NcmPlanarEngRetBuilder.EngRetTypes.SameAsEngage => "与进刀相同",
        NcmPlanarEngRetBuilder.EngRetTypes.Linear => "线性",
        NcmPlanarEngRetBuilder.EngRetTypes.Arc => "圆弧",
        NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift => "抬刀",
        _ => "与进刀相同"
    };

    private static string UnitToAttr(InheritableDoubleBuilder b)
    {
        if (b is InheritableToolDepBuilder tb && tb.Intent == ParamValueIntent.ToolDep)
            return "TOOL_PERCENT";
        return "MM";
    }

    public static bool Apply(object builder, ToolpathSettings st, Action<string> log)
    {
        if (!AppliesTo(builder))
            return false;
        if (builder is not PlanarOperationBuilder planar)
            return false;

        try
        {
            NcmPlanarBuilder nc = planar.NonCuttingBuilder;
            if (nc == null)
            {
                log("  [警告] 原生工序未提供 NonCuttingBuilder，非切削参数未应用");
                return false;
            }

            log($"  应用原生非切削参数（{builder.GetType().Name}）...");
            ApplyEngage(nc.EngageClosedAreaBuilder, nc.EngageOpenAreaBuilder, st, log);
            ApplyRetract(nc.RetractAreaBuilder, nc.RetractFinalBuilder, st, log);
            ApplyClearance(nc.ClearanceBuilder, st, log);
            LogReadback(nc, log);
            return true;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [警告] 原生非切削参数应用失败: {actual.GetType().Name}: {actual.Message}");
            return false;
        }
    }

    private static void ApplyEngage(NcmPlanarEngRetBuilder closed, NcmPlanarEngRetBuilder open,
                                    ToolpathSettings st, Action<string> log)
    {
        string closedType = CanonicalClosed(st.EngageClosed);
        string openType = CanonicalOpen(st.EngageOpen);

        // 封闭“与开放区域相同”：NX 没有 SameAsOpen 枚举，且 NX 对不适用于当前类型的字段
        // 会在 Commit 时重置（实测 NX 2606）。所以解析成开放区域的具体类型，并按该类型把参数
        // 也写到 closed builder；仅写 EngRetType 不写参数会得到 NX 默认值。
        if (closedType == "与开放区域相同")
        {
            if (openType == "与封闭区域相同")
            {
                log("  [警告] 封闭和开放进刀互相引用，无法解析；改用默认螺旋/圆弧");
                closedType = "螺旋";
                openType = "圆弧";
            }
            else
            {
                closedType = openType;
            }
        }
        else
        {
            closedType = NormalizeClosed(closedType);
        }
        openType = openType == "与封闭区域相同" ? openType : NormalizeOpen(openType);

        closed.EngRetType = MapEngageType(closedType);
        open.EngRetType = openType == "与封闭区域相同"
            ? NcmPlanarEngRetBuilder.EngRetTypes.SameAsClosed
            : MapEngageType(openType);

        NcmPlanarEngRetBuilder.MeasureHeightFrom heightFrom = st.EngageHeightFrom == "当前层"
            ? NcmPlanarEngRetBuilder.MeasureHeightFrom.CurrentLevel
            : NcmPlanarEngRetBuilder.MeasureHeightFrom.PreviousLevel;

        // ---- 封闭区域进刀参数（只写适用于当前类型的字段）----
        if (closedType == "螺旋")
            SetToolDep(closed.DiameterBuilder, st.EngageHelixDiameter, st.EngageHelixDiameterUnit, "封闭螺旋直径", log);
        if (closedType == "螺旋" || closedType == "沿形状斜进刀")
        {
            // NX 2606 同时暴露新 builder 与旧标量，两个都写，避免不同模板读不同入口。
            closed.HelicalRampAngleBuilder.Value = (double)st.EngageRampAngle;
            closed.RampAngle = (double)st.EngageRampAngle;
        }
        if (closedType == "线性" || closedType == "线性-相对于切削")
            SetToolDep(closed.LengthBuilder, st.EngageLeadLength, st.EngageLeadLengthUnit, "封闭线性进刀长度", log);
        if (closedType == "圆弧")
        {
            SetToolDep(closed.RadiusBuilder, st.EngageArcRadius, st.EngageArcRadiusUnit, "封闭圆弧进刀半径", log);
            closed.ArcAngle = (double)st.EngageArcAngle;
        }
        closed.HeightFrom = heightFrom;
        closed.HeightBuilder.Intent = ParamValueIntent.PartUnits;
        closed.HeightBuilder.Value = (double)st.EngageHeight;

        // ---- 开放区域进刀参数（与封闭区域是两套独立 builder；NX 默认开放=线性）----
        if (openType == "线性" || openType == "线性-相对于切削")
            SetToolDep(open.LengthBuilder, st.EngageLeadLength, st.EngageLeadLengthUnit, "开放线性进刀长度", log);
        if (openType == "圆弧")
        {
            SetToolDep(open.RadiusBuilder, st.EngageArcRadius, st.EngageArcRadiusUnit, "开放圆弧进刀半径", log);
            open.ArcAngle = (double)st.EngageArcAngle;
        }
        open.HeightFrom = heightFrom;
        open.HeightBuilder.Intent = ParamValueIntent.PartUnits;
        open.HeightBuilder.Value = (double)st.EngageHeight;
    }

    private static void ApplyRetract(NcmPlanarEngRetBuilder retract, NcmPlanarEngRetBuilder final,
                                     ToolpathSettings st, Action<string> log)
    {
        string type = CanonicalRetract(st.RetractType);
        retract.EngRetType = type switch
        {
            "与进刀相同" => NcmPlanarEngRetBuilder.EngRetTypes.SameAsEngage,
            "线性" => NcmPlanarEngRetBuilder.EngRetTypes.Linear,
            "圆弧" => NcmPlanarEngRetBuilder.EngRetTypes.Arc,
            "抬刀" => NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift,
            _ => NcmPlanarEngRetBuilder.EngRetTypes.SameAsEngage
        };

        // 最终退刀“与退刀相同”=继承 RetractAreaBuilder；抬刀=PlungeLift。
        final.EngRetType = CanonicalFinalRetract(st.RetractFinalType) == "抬刀"
            ? NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift
            : NcmPlanarEngRetBuilder.EngRetTypes.SameAsDefault;

        // 只写当前退刀类型实际使用的字段；“与进刀相同”由 NX 继承，写其它字段会被重置。
        if (type == "线性")
        {
            SetToolDep(retract.LengthBuilder, st.RetractLength, st.RetractLengthUnit, "退刀线性长度", log);
        }
        else if (type == "圆弧")
        {
            SetToolDep(retract.RadiusBuilder, st.RetractArcRadius, st.RetractArcRadiusUnit, "退刀圆弧半径", log);
            retract.ArcAngle = (double)st.RetractArcAngle;
        }
    }

    private static void ApplyClearance(NcmClearanceBuilder clearance, ToolpathSettings st, Action<string> log)
    {
        // 与 UDOP 的 SafeClearance 一致：以安全距离在自动安全平面上方留出余量。
        clearance.ClearanceType = NcmClearanceBuilder.ClearanceTypes.Automatic;
        clearance.SafeDistance = (double)st.SafeClearance;
        log($"  原生安全距离: 自动安全平面 + {st.SafeClearance} mm");
    }

    private static void LogReadback(NcmPlanarBuilder nc, Action<string> log)
    {
        NcmPlanarEngRetBuilder c = nc.EngageClosedAreaBuilder;
        NcmPlanarEngRetBuilder o = nc.EngageOpenAreaBuilder;
        NcmPlanarEngRetBuilder r = nc.RetractAreaBuilder;
        log("  原生非切削读回: "
            + $"封闭={c.EngRetType}(直径={F(c.DiameterBuilder)}/{UnitTag(c.DiameterBuilder)}, 半径={F(c.RadiusBuilder)}/{UnitTag(c.RadiusBuilder)}, 长度={F(c.LengthBuilder)}/{UnitTag(c.LengthBuilder)}, 斜坡角={c.RampAngle.ToString("0.###", CultureInfo.InvariantCulture)}, 高度={F(c.HeightBuilder)}/{UnitTag(c.HeightBuilder)}/{c.HeightFrom}), "
            + $"开放={o.EngRetType}(半径={F(o.RadiusBuilder)}/{UnitTag(o.RadiusBuilder)}, 弧角={o.ArcAngle.ToString("0.###", CultureInfo.InvariantCulture)}, 长度={F(o.LengthBuilder)}/{UnitTag(o.LengthBuilder)}, 高度={F(o.HeightBuilder)}/{UnitTag(o.HeightBuilder)}/{o.HeightFrom}); "
            + $"退刀={r.EngRetType}(长度={F(r.LengthBuilder)}/{UnitTag(r.LengthBuilder)}, 半径={F(r.RadiusBuilder)}/{UnitTag(r.RadiusBuilder)}, 弧角={r.ArcAngle.ToString("0.###", CultureInfo.InvariantCulture)}), 最终退刀={nc.RetractFinalBuilder.EngRetType}; "
            + $"安全距离={nc.ClearanceBuilder.SafeDistance.ToString("0.###", CultureInfo.InvariantCulture)}");
    }

    private static string F(InheritableDoubleBuilder b) => b.Value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string UnitTag(InheritableDoubleBuilder b) =>
        b is InheritableToolDepBuilder tb && tb.Intent == ParamValueIntent.ToolDep ? "刀具%" : "mm";

    private static void SetToolDep(InheritableToolDepBuilder builder, decimal value, string unit,
                                   string name, Action<string> log)
    {
        ParamValueIntent intent = UnitIntent(unit);
        builder.Intent = intent;
        builder.Value = (double)value;
        log($"    {name}={value}({(intent == ParamValueIntent.ToolDep ? "刀具%" : "mm")})");
    }

    private static ParamValueIntent UnitIntent(string? unit)
    {
        string u = (unit ?? "").Trim().ToUpperInvariant();
        return u is "TOOL_PERCENT" or "TOOLPERCENT" or "%" or "刀具%" ? ParamValueIntent.ToolDep : ParamValueIntent.PartUnits;
    }

    private static NcmPlanarEngRetBuilder.EngRetTypes MapEngageType(string canonical) => canonical switch
    {
        "螺旋" => NcmPlanarEngRetBuilder.EngRetTypes.Helical,
        "沿形状斜进刀" => NcmPlanarEngRetBuilder.EngRetTypes.RampOnShape,
        "插削" => NcmPlanarEngRetBuilder.EngRetTypes.PlungeLift,
        "线性" => NcmPlanarEngRetBuilder.EngRetTypes.Linear,
        "线性-相对于切削" => NcmPlanarEngRetBuilder.EngRetTypes.LinearRelativeCut,
        "圆弧" => NcmPlanarEngRetBuilder.EngRetTypes.Arc,
        "与封闭区域相同" => NcmPlanarEngRetBuilder.EngRetTypes.SameAsClosed,
        "无" => NcmPlanarEngRetBuilder.EngRetTypes.None,
        _ => NcmPlanarEngRetBuilder.EngRetTypes.None
    };

    /// <summary>
    /// 规范化封闭/开放进刀类型。封闭允许“与开放区域相同”，开放允许“与封闭区域相同”；
    /// 其余未知值回退各自默认值，防止 Typo 被静默映射成“无”。
    /// </summary>
    private static string NormalizeClosed(string raw) => raw switch
    {
        "螺旋" or "沿形状斜进刀" or "插削" or "无" or "线性" or "线性-相对于切削" or "圆弧" => raw,
        _ => "螺旋"
    };

    private static string NormalizeOpen(string raw) => raw switch
    {
        "线性" or "线性-相对于切削" or "圆弧" or "无" => raw,
        _ => "圆弧"
    };

    private static string CanonicalClosed(string? raw) => (raw ?? "").Trim() switch
    {
        "与开放区域相同" or "SameAsOpen" => "与开放区域相同",
        "螺旋" or "Helix" or "Helical" => "螺旋",
        "沿形状斜进刀" or "斜进刀" or "RampOnShape" or "Ramp" => "沿形状斜进刀",
        "插削" or "Plunge" => "插削",
        "无" or "None" => "无",
        _ => "螺旋"
    };

    private static string CanonicalOpen(string? raw) => (raw ?? "").Trim() switch
    {
        "与封闭区域相同" or "SameAsClosed" => "与封闭区域相同",
        "线性" or "Linear" => "线性",
        "线性-相对于切削" or "LinearRelativeToCut" or "LinearRelative" => "线性-相对于切削",
        "圆弧" or "Arc" => "圆弧",
        "无" or "None" => "无",
        _ => "圆弧"
    };

    private static string CanonicalRetract(string? raw) => (raw ?? "").Trim() switch
    {
        "与进刀相同" or "SameAsEngage" => "与进刀相同",
        "线性" or "Linear" => "线性",
        "圆弧" or "Arc" => "圆弧",
        "抬刀" or "Lift" => "抬刀",
        _ => "与进刀相同"
    };

    private static string CanonicalFinalRetract(string? raw) => (raw ?? "").Trim() switch
    {
        "与退刀相同" or "SameAsRetract" => "与退刀相同",
        "抬刀" or "Lift" => "抬刀",
        _ => "与退刀相同"
    };
}
