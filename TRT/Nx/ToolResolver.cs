using NXOpen;
using NXOpen.CAM;
using NXOpen.UF;

namespace TRT;

/// <summary>
/// 刀具解析：把「刀具库里的刀具」变成 NX 部件里真实可用的刀具。
///
///   1. 部件里已有同名刀具 → 直接复用
///   2. 没有 → 按刀具库定义在 NX 里创建
///
/// 创建刀具走 UF 路线（参考 NX 二次开发资料）：
///     UF_SETUP_ask_setup            取加工项目
///     UF_SETUP_ask_mct_null         取机床视图"未用项"节点（刀具根节点）
///     UF_CUTTER_create              按 类型/子类型 创建刀具
///     UF_OBJ_set_name               命名
///     UF_NCGROUP_can_accept_member  判断能否插入
///     UF_NCGROUP_accept_member      插入节点 ← 这一步漏了刀具就是"孤立对象"
///     UF_PARAM_set_double_value     设置直径 / 刀长 / 刃长 / 圆角
///
/// 注意：NXOpen 的 CAMGroupCollection.CreateTool(...) 在 2606 上对任何
/// type/subtype 组合都报"输入参数超出范围"，不能用，必须走 UF。
/// </summary>
internal static class ToolResolver
{
    /// <summary>按名称找刀具；找不到返回 null</summary>
    public static NCGroup? FindByName(CAMSetup setup, string toolName)
    {
        if (string.IsNullOrWhiteSpace(toolName)) return null;

        // 1) 程序视图的组集合
        try
        {
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
            {
                if (o is NXOpen.CAM.Tool t &&
                    string.Equals(t.Name, toolName, StringComparison.OrdinalIgnoreCase))
                    return t;
            }
        }
        catch { }

        // 2) 机床视图（未用项）里的刀具不在上面的集合中，用 UF 按名字查
        try
        {
            Tag found = default;
            NxRemoting.Uf!.Obj.CycleByName(toolName, ref found);

            if (Convert.ToInt32(found) != 0)
            {
                TaggedObject? obj = NxRemoting.Session!.GetObjectManager().GetTaggedObject(found);
                if (obj is NCGroup g) return g;
            }
        }
        catch { }

        return null;
    }

    /// <summary>取可用刀具：先找同名，找不到就按 def 创建</summary>
    public static NCGroup? Resolve(CAMSetup setup, string toolName, ToolDef? def, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(toolName))
        {
            log("[提示] 没有选择刀具");
            return null;
        }

        NCGroup? existing = FindByName(setup, toolName);
        if (existing != null)
        {
            log($"复用部件里已有的刀具: {toolName}");
            return existing;
        }

        if (def == null)
        {
            log($"[提示] 部件里没有刀具 {toolName}，刀具库里也查不到该定义");
            ListAvailable(setup, log);
            return null;
        }

        NCGroup? created = Create(setup, def, log);
        if (created == null)
        {
            log($"[提示] 自动创建刀具失败，请先在 NX 刀具视图里建成 {def.Name}");
            ListAvailable(setup, log);
        }
        return created;
    }

    // ------------------------------------------------------------------
    // 创建刀具（UF 路线）
    // ------------------------------------------------------------------
    /// <summary>建刀入口：优先用 journal 的标准路线，失败再回退到 UF 路线</summary>
    private static NCGroup? Create(CAMSetup setup, ToolDef def, Action<string> log)
    {
        NCGroup? tool = CreateViaBuilder(setup, def, log);
        if (tool != null) return tool;

        log("  [回退] 改用 UF 路线建刀 ...");
        return CreateViaUf(setup, def, log);
    }

    /// <summary>
    /// 按 NX journal 录制的标准路线建刀（Document\Record\Record刀具创建.cs）：
    ///
    ///     NCGroup tool = CAMGroupCollection.CreateToolWithUserName(
    ///         parent, "mill_contour", "MILL"|"BALL_MILL",
    ///         UseDefaultName.False, name, name);
    ///
    ///     MillToolBuilder b = CAMGroupCollection.CreateMillToolBuilder((Tool)tool);
    ///     b.TlDiameterBuilder.Value  = 直径;
    ///     b.TlHeightBuilder.Value    = 刀长;
    ///     b.TlFluteLnBuilder.Value   = 刃长;
    ///     b.TlNumFlutesBuilder.Value = 刃数;
    ///     b.TlCor1RadBuilder.Value   = 圆角;
    ///     b.TlNumberBuilder.Value    = 刀号;
    ///     b.TlAdjRegBuilder.Value    = 调整号;
    ///     b.TlCutcomRegBuilder.Value = 切补号;
    ///     b.Commit(); b.Destroy();
    ///
    /// 相比 UF 路线的优势：能设刀号/补正号/刃数，且直接建在指定父组（刀槽）下。
    /// </summary>
    private static NCGroup? CreateViaBuilder(CAMSetup setup, ToolDef def, Action<string> log)
    {
        // ---- 父组：优先刀槽，否则机床组 ----
        NCGroup? parent = null;

        if (def.PocketNo.HasValue)
        {
            int capacity = ToolDb.GetPocketCapacity(def.PocketNo.Value);
            if (capacity < 1) capacity = Math.Max(1, ToolDb.CountByPocket(def.PocketNo.Value));

            parent = PocketResolver.Ensure(setup, def.PocketNo.Value, def.PocketName, capacity, log);
        }

        parent ??= PocketResolver.FindMachine(setup);

        if (parent == null)
        {
            log("  [回退原因] 找不到机床组");
            return null;
        }

        // ---- 建刀（类型映射见 MapToolType）----
        (string typeName, string subtype, ToolKind kind) = MapToolType(def.Type, log);

        Tool? tool;
        try
        {
            tool = (Tool)setup.CAMGroupCollection.CreateToolWithUserName(
                parent, typeName, subtype,
                NCGroupCollection.UseDefaultName.False, def.Name, def.Name);

            log($"  已创建刀具 {def.Name}（{typeName}/{subtype}，挂在「{parent.Name}」下）");
        }
        catch (Exception ex)
        {
            log("  [回退原因] CreateToolWithUserName 失败: " + ex.Message);
            return null;
        }

        // ---- 用 builder 设参数（不同刀类用不同 builder）----
        try
        {
            object b = kind switch
            {
                ToolKind.Drill => setup.CAMGroupCollection.CreateDrillStdToolBuilder(tool),
                ToolKind.Tap => setup.CAMGroupCollection.CreateDrillTapToolBuilder(tool),
                ToolKind.TCutter => setup.CAMGroupCollection.CreateTToolBuilder(tool),
                _ => setup.CAMGroupCollection.CreateMillToolBuilder(tool)
            };

            ApplyToolParams(b, def, kind, log);

            // ★ Commit() 返回值可能是一个新对象，必须接住 —— 用旧 handle 会在关闭部件时崩溃
            object? committed = b.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(b, null);
            b.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(b, null);

            if (committed is NCGroup g) tool = (Tool)g;
        }
        catch (Exception ex)
        {
            log("  [警告] 设置刀具参数失败: " + ex.Message);
        }

        return tool;
    }

    /// <summary>刀具大类（决定用哪个 builder）</summary>
    private enum ToolKind { Mill, Drill, Tap, TCutter }

    /// <summary>
    /// 刀具类型映射。所有子类型名均来自用户录制的 NX journal：
    ///
    ///   平底 / 圆鼻 → mill_contour / MILL        Record刀具创建.cs
    ///   球头        → mill_contour / BALL_MILL   Record刀具创建.cs
    ///   钻头        → hole_making  / STD_DRILL   Record钻刀创建.cs
    ///   丝锥        → hole_making  / TAP         Record丝锥创建.cs
    ///   T型刀       → mill_contour / T_CUTTER    RecordT型刀创建.cs
    /// </summary>
    private static (string typeName, string subtype, ToolKind kind) MapToolType(string cnType, Action<string> log)
    {
        switch (cnType)
        {
            case "球头": return ("mill_contour", "BALL_MILL", ToolKind.Mill);
            case "钻头": return ("hole_making", "STD_DRILL", ToolKind.Drill);
            case "丝锥": return ("hole_making", "TAP", ToolKind.Tap);
            case "T型刀": return ("mill_contour", "T_CUTTER", ToolKind.TCutter);

            default:    // 平底 / 圆鼻 / 未知
                return ("mill_contour", "MILL", ToolKind.Mill);
        }
    }

    /// <summary>
    /// 设置刀具参数。
    /// MillToolBuilder / DrillStdToolBuilder / DrillTapToolBuilder / TToolBuilder
    /// 的属性名基本一致，用反射统一处理，避免四份重复代码。
    /// </summary>
    private static void ApplyToolParams(object b, ToolDef def, ToolKind kind, Action<string> log)
    {
        SetDouble(b, "TlDiameterBuilder", def.Diameter);
        SetDouble(b, "TlHeightBuilder", def.EffectiveLength);
        SetDouble(b, "TlFluteLnBuilder", def.FluteLength);

        // 颈部直径：只有 T 型刀用得上（ND），平底/球头/钻头/丝锥不设置
        if (kind == ToolKind.TCutter && def.NeckDia.HasValue && def.NeckDia.Value > 0)
            SetDouble(b, "TlShankDiaBuilder", def.NeckDia.Value);

        string extra = "";

        switch (kind)
        {
            case ToolKind.Drill:
                SetDouble(b, "TlPointAngBuilder", 118.0);   // 标准钻头刀尖角
                extra = "  刀尖角118°";
                break;

            case ToolKind.Tap:
                SetDouble(b, "TlIncludedAngBuilder", 60.0); // 螺纹角

                // 螺距优先级：刀具库填的 > 丝锥标准表按公称直径查 > 默认 1.0
                double pitch = def.Pitch ?? ToolDb.GetTapPitch(def.Diameter);
                if (pitch <= 0) pitch = 1.0;

                SetDouble(b, "TlPitchBuilder", pitch);
                extra = $"  螺纹角60°  螺距{pitch}" + (def.Pitch.HasValue ? "" : "(按标准表)");
                break;

            case ToolKind.Mill:
                // 球头刀不需要单独设圆角
                if (def.Type != "球头" && def.Corner > 0)
                    SetDouble(b, "TlCor1RadBuilder", def.Corner);
                break;
        }

        SetString(b, "Description", string.IsNullOrWhiteSpace(def.Note) ? def.Name : def.Note);

        // ---- 刀号 / 刀补 ----
        // 统一规则（用户 2026-12-03 要求）：
        //   刀具库里**没填** → 一律用 NX 原生继承（从所在刀槽继承），不做局部定义
        //   刀具库里**填了** → 才局部定义
        // 这样避免"刀具上另设一套编号"和刀槽不一致导致撞刀。
        bool toolNoExplicit = int.TryParse(def.ToolNo, out int toolNo) && toolNo > 0;
        bool adjExplicit = int.TryParse(def.OffsetNo, out int adj) && adj > 0;

        if (toolNoExplicit) SetInt(b, "TlNumberBuilder", toolNo);
        else SetInherit(b, "TlNumberBuilder");

        if (adjExplicit)
        {
            SetInt(b, "TlAdjRegBuilder", adj);
            SetInt(b, "TlCutcomRegBuilder", adj);
        }
        else
        {
            SetInherit(b, "TlAdjRegBuilder");
            SetInherit(b, "TlCutcomRegBuilder");
        }

        if (!string.IsNullOrWhiteSpace(def.HolderName))
            SetString(b, "TlHolderDescription", def.HolderName);

        string neigh = (kind == ToolKind.TCutter && def.NeckDia.HasValue)
            ? $"  颈径{def.NeckDia.Value}" : "";
        log($"    尺寸: D{def.Diameter} R{def.Corner} 刃长{def.FluteLength} 长度{def.EffectiveLength}{neigh}{extra}");
        log(toolNoExplicit ? $"    刀号 T{toolNo}（局部定义）" : "    刀号：继承刀槽编号");
        log(adjExplicit ? $"    刀补 D{adj}（局部定义）" : "    刀补：继承刀槽编号");
    }

    /// <summary>设置 "xxxBuilder.Value = double"</summary>
    private static void SetDouble(object b, string propName, double value)
    {
        try
        {
            object? inner = b.GetType().GetProperty(propName)?.GetValue(b);
            inner?.GetType().GetProperty("Value")?.SetValue(inner, value);
        }
        catch { }
    }

    /// <summary>设置 "xxxBuilder.Value = int"</summary>
    private static void SetInt(object b, string propName, int value)
    {
        try
        {
            object? inner = b.GetType().GetProperty(propName)?.GetValue(b);
            inner?.GetType().GetProperty("Value")?.SetValue(inner, value);
        }
        catch { }
    }

    /// <summary>设置普通字符串属性</summary>
    private static void SetString(object b, string propName, string value)
    {
        try
        {
            b.GetType().GetProperty(propName)?.SetValue(b, value);
        }
        catch { }
    }

    /// <summary>
    /// 把某个 Inheritable*Builder 设为「继承」（InheritanceStatus = true），
    /// 不做局部定义。这样刀具的刀补会从所在刀槽继承。
    /// </summary>
    private static void SetInherit(object b, string propName)
    {
        try
        {
            object? inner = b.GetType().GetProperty(propName)?.GetValue(b);
            inner?.GetType().GetProperty("InheritanceStatus")?.SetValue(inner, true);
        }
        catch { }
    }

    // ------------------------------------------------------------------
    // UF 路线（备用）：UFCutter.Create + AcceptMember + SetDoubleValue
    // ------------------------------------------------------------------
    private static NCGroup? CreateViaUf(CAMSetup setup, ToolDef def, Action<string> log)
    {
        UFSession uf = NxRemoting.Uf!;
        string subtype = def.Type == "球头" ? "BALL_MILL" : "MILL";

        // ---- 1. 加工项目 + 刀具根节点 ----
        Tag setupTag, mctNull;
        try
        {
            uf.Setup.AskSetup(out setupTag);
            uf.Setup.AskMctNull(setupTag, out mctNull);
            log($"加工项目 tag={setupTag}，刀具根节点 tag={mctNull}");
        }
        catch (Exception ex)
        {
            log("[失败] 取加工项目/刀具根节点: " + ex.Message);
            return null;
        }

        // ---- 2. 创建 cutter ----
        Tag toolTag;
        try
        {
            uf.Cutter.Create("mill_planar", subtype, out toolTag);
            log($"已创建 cutter (mill_planar/{subtype}), tag={toolTag}");
        }
        catch (Exception ex)
        {
            log("[失败] UFCutter.Create: " + ex.Message);
            return null;
        }

        // ---- 3. 挂到刀槽（有刀槽号时）或刀具根节点 ----
        Tag parentTag = mctNull;
        if (def.PocketNo.HasValue)
        {
            // 容量：优先取刀槽表里配置的值；没配置就按刀具数量兜底
            int capacity = ToolDb.GetPocketCapacity(def.PocketNo.Value);
            if (capacity < 1) capacity = Math.Max(1, ToolDb.CountByPocket(def.PocketNo.Value));

            NCGroup? pocket = PocketResolver.Ensure(
                setup, def.PocketNo.Value, def.PocketName, capacity, log);

            if (pocket != null) parentTag = pocket.Tag;
        }

        try
        {
            bool canAccept;
            string reason;
            uf.Ncgroup.CanAcceptMember(parentTag, toolTag, out canAccept, out reason);

            if (canAccept)
            {
                uf.Ncgroup.AcceptMember(parentTag, toolTag);
                log(parentTag.Equals(mctNull)
                    ? "  已挂到机床视图「未用项」节点"
                    : "  已挂到刀槽节点");
            }
            else
            {
                log($"  [失败] 节点不接受该刀具: {reason}");
                return null;
            }
        }
        catch (Exception ex)
        {
            log("[失败] 挂接刀具到节点: " + ex.Message);
            return null;
        }

        // ---- 4. 命名 ----
        try
        {
            uf.Obj.SetName(toolTag, def.Name);
            log($"  名称: {def.Name}");
        }
        catch (Exception ex)
        {
            log("  [提示] 命名失败（不影响使用）: " + ex.Message);
        }

        // ---- 5. 设置尺寸 ----
        try
        {
            uf.Param.SetDoubleValue(toolTag, UFConstants.UF_PARAM_TL_DIAMETER, def.Diameter);
            uf.Param.SetDoubleValue(toolTag, UFConstants.UF_PARAM_TL_HEIGHT, def.EffectiveLength);
            uf.Param.SetDoubleValue(toolTag, UFConstants.UF_PARAM_TL_FLUTE_LN, def.FluteLength);
            uf.Param.SetDoubleValue(toolTag, UFConstants.UF_PARAM_TL_COR1_RAD, def.Corner);

            log($"  尺寸: D{def.Diameter} R{def.Corner} 刃长{def.FluteLength} 长度{def.EffectiveLength}");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置尺寸失败: " + ex.Message);
        }

        // ---- 6. 取回对象 ----
        return Locate(setup, def.Name, toolTag, log);
    }

    /// <summary>按名称（改名成功时）或 tag 找回 NCGroup</summary>
    private static NCGroup? Locate(CAMSetup setup, string name, Tag toolTag, Action<string> log)
    {
        // 策略 1/2：在程序视图的组集合里找（有名字优先，其次比 tag）
        try
        {
            TaggedObject[] groups = setup.CAMGroupCollection.ToArray();

            foreach (TaggedObject o in groups)
            {
                if (o is NXOpen.CAM.Tool t &&
                    string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    log($"  已定位(按名称): {t.Name}");
                    return t;
                }
            }

            int want = Convert.ToInt32(toolTag);
            foreach (TaggedObject o in groups)
            {
                if (o is NCGroup g && Convert.ToInt32(g.Tag) == want)
                {
                    log($"  已定位(按tag): {g.Name}");
                    return g;
                }
            }
        }
        catch (Exception ex)
        {
            log("  组集合查找失败: " + ex.Message);
        }

        // 策略 3：Session.GetObjectManager
        try
        {
            TaggedObject? obj = NxRemoting.Session!.GetObjectManager().GetTaggedObject(toolTag);
            if (obj is NCGroup g3)
            {
                log($"  已定位(GetObjectManager): {g3.Name}");
                return g3;
            }
        }
        catch (Exception ex)
        {
            log("  GetObjectManager 失败: " + ex.Message);
        }

        // 策略 4：NXObjectManager.Get（静态）
        try
        {
            TaggedObject? o4 = NXOpen.Utilities.NXObjectManager.Get(toolTag);
            if (o4 is NCGroup g4)
            {
                log($"  已定位(NXObjectManager): {g4.Name}");
                return g4;
            }
        }
        catch (Exception ex)
        {
            log("  NXObjectManager 失败: " + ex.Message);
        }

        log("[失败] 刀具已创建但无法取回对象引用");
        return null;
    }

    /// <summary>列出部件里现有刀具，便于排查</summary>
    private static void ListAvailable(CAMSetup setup, Action<string> log)
    {
        var names = new List<string>();
        try
        {
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
            {
                if (o is NXOpen.CAM.Tool t) names.Add(t.Name);
            }
        }
        catch { }

        log(names.Count > 0
            ? "       部件里现有刀具: " + string.Join(", ", names)
            : "       部件里没有任何刀具");
    }

    /// <summary>从刀具库按名称查定义</summary>
    public static ToolDef? FindDefinition(string toolName)
    {
        if (string.IsNullOrWhiteSpace(toolName)) return null;
        foreach (ToolDef t in ToolDb.Load())
        {
            if (string.Equals(t.Name, toolName, StringComparison.OrdinalIgnoreCase)) return t;
        }
        return null;
    }
}
