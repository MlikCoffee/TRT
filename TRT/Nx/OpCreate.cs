using System.Reflection;
using NXOpen;
using NXOpen.CAM;
using NXOpen.UF;

namespace TRT;

/// <summary>
/// 在 NX 部件里创建 CAM 工序并生成刀路。
///
/// 通过 Remoting 调用时，Session / Part 都是 NX 进程里的真实对象，
/// 所以这里的每个调用都等价于在 NX 内部执行。
/// </summary>
internal static class OpCreate
{
    public static bool OnPart(Session session, Part part,
                              string typeName, string subtypeName, string opName,
                              string toolName,
                              ToolpathSettings? settings,
                              Tag bodyTag,
                              Action<string> log,
                              bool stopAfterGeometry = false,
                              bool skipGenerate = false,
                              List<Tag[]>? faceSets = null,
                              Tag blankTag = default,
                              Tag checkTag = default,
                              Tag[]? boundaryTags = null,
                              Tag floorTag = default)
    {
        _sess = session;    // 后面所有方法统一用这个，别用静态 GetSession()

        CAMSetup? setup = part.CAMSetup;
        if (setup == null)
        {
            log("[失败] 当前部件没有 CAM 设置（不是加工部件）");
            return false;
        }

        // ---- 自动挑选父组 ----
        NCGroup? program = null, method = null, millMethod = null, tool = null, geom = null;
        NCGroup? plainProgram = null;   // 没有 PROGRAM 时的兜底程序组
        var methodNames = new List<string>();
        int groupCount = 0;

        foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
        {
            if (o is not NCGroup g) continue;
            groupCount++;

            string nm = g.Name ?? "";
            string up = nm.ToUpperInvariant();

            if (g is NXOpen.CAM.Tool)
            {
                // 刀具组：不再记录"第一把刀"（原来给 ?? firstTool 兜底用，已拆除）
            }
            else if (g is Method)
            {
                methodNames.Add(nm);
                if (up.Contains("MILL")) millMethod ??= g;
                method ??= g;
            }
            else
            {
                // 注意：OrientGeometry / FeatureGeometry 也是 NCGroup 子类，这里只认纯 NCGroup
                bool isPlainGroup = g.GetType().Name == "NCGroup";

                if (geom == null && up.Contains("WORKPIECE")) geom = g;
                else if (isPlainGroup)
                {
                    if (up == "PROGRAM" || up == "NC_PROGRAM") { program ??= g; }
                    else plainProgram ??= g;
                }
            }
        }

        // 有些部件没有名为 PROGRAM 的组（例如只建了 1、2、3… 子程序组），
        // 这时用第一个普通程序组兜底，否则父组不全无法建工序
        if (program == null && plainProgram != null)
        {
            log($"没有 PROGRAM 组，改用程序组「{plainProgram.Name}」");
            program = plainProgram;
        }

        // ---- 把选中的实体赋给 WORKPIECE 的部件几何 ----
        // 客户端只传 Tag，这里才解析成对象（避免客户端长期持有 NX 对象代理）
        if (geom != null && Convert.ToInt32(bodyTag) != 0)
        {
            try
            {
                TaggedObject? body = session.GetObjectManager().GetTaggedObject(bodyTag);
                if (body != null) AssignBodyToGeometry(setup, geom, body, blankTag, checkTag, log);
                else log("  [警告] 找不到选中的实体（tag=" + Convert.ToInt32(bodyTag) + "）");
            }
            catch (Exception ex)
            {
                log("  [警告] 解析实体失败: " + ex.Message);
            }
        }

        method = millMethod ?? method;

        // —— 实验用：只做几何赋值就停 ——
        if (stopAfterGeometry)
        {
            log("[实验] 已在赋几何后停止");
            return true;
        }

        // ---- 刀具：优先用界面选中的，必要时按刀具库创建 ----
        log($"选择刀具: {toolName}");
        ToolDef? def = ToolResolver.FindDefinition(toolName);
        if (def != null)
            log($"  刀具库定义: {def.Type} D{def.Diameter} R{def.Corner} 刃长{def.FluteLength}");
        // 不兜底：找不到刀就停，绝不自动换一把
        tool = ToolResolver.Resolve(setup, toolName, def, log);
        if (tool == null)
        {
            log($"[失败] 找不到刀具「{toolName}」——已停止，不会自动换刀（防止撞机）");
            return false;
        }

        // 兜底：从第一个工序继承（部件可能一道工序都没有）
        NXOpen.CAM.Operation? src = null;
        var opArray = setup.CAMOperationCollection.ToArray();
        foreach (TaggedObject o in opArray)
        {
            if (o is NXOpen.CAM.Operation op) { src = op; break; }
        }

        if (src != null)
        {
            program ??= src.ParentProgramOrder;
            method ??= src.ParentMachineMethod;
            // tool 不继承：抄上一道工序的刀，操作工不知道程序用了哪把刀 → 撞机
            geom ??= src.ParentGeometry;
        }
        else
        {
            log($"部件里没有已有工序（工序数 {opArray.Length}），直接使用找到的组");
        }

        log($"组数量: {groupCount}");
        log($"可选方法: {string.Join(", ", methodNames)}");
        log($"父组: P={NameOf(program)} M={NameOf(method)} T={NameOf(tool)} G={NameOf(geom)}");

        if (program == null || method == null || tool == null || geom == null)
        {
            log("[失败] 父组不全，无法创建工序。当前部件里的组：");
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
            {
                if (o is NCGroup g)
                    log($"    [{g.GetType().Name}] {g.Name}");
            }
            return false;
        }

        if (NameOf(tool) == "NONE")
            log("⚠ 刀具组为 NONE，刀路可能为空");

        // ---- 切削面积：建一个 MILL_AREA 几何组，工序挂在它下面 ----
        // NX 的真实结构（journal 实证：Record切割面积创建创建.cs）：
        //   WORKPIECE
        //     └── MILL_AREA（几何组，切削面积存在这里）
        //           └── 工序
        // 所以切削面积不是设在工序 builder 上，而是设在几何组上。
        // ---- 创建 ----
        string uniqueName = MakeUniqueName(setup, opName, log);
        NCGroup opGeom = geom;
        bool boundaryInGroup = false, floorInGroup = false;
        bool hasBoundary = boundaryTags != null && boundaryTags.Length > 0;
        bool hasFloor = Convert.ToInt32(floorTag) != 0;

        // ---- 平面铣：按 NX 原生结构先建 MILL_BND 几何组 ----
        // 2026-12-27 的 Record边界特征.cs 实证：部件边界和底面挂在几何组上，
        // 工序随后挂在该组下面。这里优先走原生结构；不成功再由下面的
        // AssignPlanarFloor / AssignPlanarBoundary 兜底。
        if (typeName == "mill_planar" && subtypeName == "PLANAR_MILL" && hasBoundary)
        {
            NCGroup? bndGroup = CreatePlanarBoundaryGroup(setup, part, geom,
                boundaryTags, floorTag, log, out bool boundaryOk, out bool floorOk);
            if (bndGroup != null)
            {
                opGeom = bndGroup;
                boundaryInGroup = boundaryOk;
                floorInGroup = floorOk;
                log($"平面铣父几何组: {bndGroup.Name}（边界{ (boundaryOk ? "已写入" : "待兜底") } / 底面{ (floorOk ? "已写入" : "待兜底") }）");
            }
        }

        NXOpen.CAM.Operation newOp;
        try
        {
            newOp = setup.CAMOperationCollection.Create(
                program!, method!, tool!, opGeom!,
                typeName, subtypeName,
                NXOpen.CAM.OperationCollection.UseDefaultName.False,
                uniqueName);

            log($"[成功] 已创建工序: {newOp.Name}  ({newOp.GetType().Name})");
        }
        catch (Exception ex)
        {
            log("[失败] 创建工序: " + ex.Message);
            log($"       typeName={typeName}, subtypeName={subtypeName}");
            return false;
        }

        // ---- MILL_USER（用户定义铣）：设 CAM API 退出名 → 我们的 UDOP DLL ----
        if (typeName == "generic_motion" && subtypeName == "MILL_USER")
        {
            try
            {
                NXOpen.CAM.MillUserDefinedBuilder ub =
                    setup.CAMOperationCollection.CreateMillUserDefinedBuilder(newOp);
                ub.EnvVarName = "TRT_UDOP";
                NXObject res = ub.Commit();   // Commit 返回值必须接住
                ub.Destroy();
                if (res is NXOpen.CAM.Operation opAfter) newOp = opAfter;
                log("[成功] MILL_USER：CAM API 退出名 = TRT_UDOP");
            }
            catch (Exception ex)
            {
                log("[警告] MILL_USER 设退出名失败: " + ex.Message);
            }
        }

        // ---- 切削面积（写在工序的 CutAreaGeometry 上）----
        // 注意：不要走 MILL_AREA 几何组那条路（CreateMillAreaGeomBuilder 会报
        //      「无法加载 DLL libuginit」，实测 2026-12-03）。
        if (faceSets != null && faceSets.Count > 0)
            AssignCutAreaOnOp(setup, part, ref newOp, faceSets, log);

        // ---- 平面铣：底面（面）→ Geometry.FloorPlane ----
        if (hasFloor && !floorInGroup)
        {
            log("[平面铣] 底面：写入 Geometry.FloorPlane ...");
            if (!AssignPlanarFloor(setup, part, ref newOp, floorTag, log))
            {
                log("[失败] 平面铣底面未设置——已停止，不生成空刀路");
                return false;
            }
        }

        // ---- 平面铣：边界（曲线/边）→ PartBoundary ----
        if (hasBoundary && !boundaryInGroup)
            AssignPlanarBoundary(setup, ref newOp, boundaryTags!, log);

        // ---- 平面铣：开放边界 + 跟随部件 = 空刀轨（录制件 980001），强制轮廓 ----
        // 本工具建的是 Open 边界；NX 原生录制件里默认「跟随部件」生成失败，
        // 改成「轮廓 (Profile)」后才生成 144mm 刀轨。
        if (typeName == "mill_planar" && subtypeName == "PLANAR_MILL" &&
            hasBoundary && settings != null && settings.CutPattern != "轮廓")
        {
            log($"[平面铣] 开放边界不能使用「{settings.CutPattern}」生成刀路，切削模式改为「轮廓」");
            settings.CutPattern = "轮廓";
        }

        // ---- 应用切削参数 ----
        if (settings != null)
        {
            ApplyParameters(newOp, settings, log);
            ApplyFeedsAndDepth(setup, ref newOp, settings, log);
        }


        // ---- 生成 ----
        if (skipGenerate)
        {
            log("[实验] 已跳过生成刀路");
            return true;
        }

        try
        {
            log("正在生成刀路 ...");
            setup.GenerateToolPath(new CAMObject[] { newOp });
        }
        catch (Exception ex)
        {
            log("[失败] 生成刀路: " + ex.Message);
            return false;
        }

        // ---- 结果 ----
        // 注意：Remoting 下不能 foreach CAMMoveCollection，改用刀轨长度判断
        double len = -1;
        try { len = newOp.GetToolpathLength(); } catch { }

        log($"刀轨长度: {len}");
        try { log($"工序状态: {newOp.GetStatus()}"); } catch { }

        bool ok = len > 0;
        log(ok ? "[成功] 刀路已生成" : "❌ 刀路为空（几何或参数未设置）");
        return ok;
    }

    /// <summary>
    /// 判断某个体是否已经在几何集合里。
    ///
    /// 为什么需要：如果 WORKPIECE 的部件几何里已经有这个体，
    /// 再次 geo.AppendGeometrySet(...) 会让 NX 抛「内部错误：内存访问违例」
    /// （2026-12-14 在部件 38-A00 上复现；2026-12-02 也出现过一次）。
    /// </summary>
    private static bool GeometryContains(Geometry geo, DisplayableObject target, Action<string> log)
    {
        try
        {
            object? list = GetProp(geo, "GeometryList");
            log("      [几何检查] GeometryList = " + (list?.GetType().Name ?? "null"));

            object? contents = list?.GetType().GetMethod("GetContents", Type.EmptyTypes)
                                   ?.Invoke(list, null);

            if (contents is not Array sets)
            {
                log("      [几何检查] GetContents = " + (contents?.GetType().Name ?? "null"));
                return false;
            }

            log($"      [几何检查] 集数 = {sets.Length}");

            foreach (object? set in sets)
            {
                if (set == null) continue;

                object? col = GetProp(set, "ScCollector");
                object? objs = col?.GetType().GetMethod("GetObjects", Type.EmptyTypes)
                                   ?.Invoke(col, null);

                int cnt = 0;

                if (objs is System.Collections.IEnumerable en)
                {
                    foreach (object? o in en)
                    {
                        cnt++;
                        if (o is TaggedObject t)
                        {
                            log($"      [几何检查] 集对象: {o.GetType().Name} tag={t.Tag} 目标={target.Tag}");

                            if (t.Tag == target.Tag || Convert.ToInt64(t.Tag) == Convert.ToInt64(target.Tag))
                                return true;
                        }
                    }
                }

                log($"      [几何检查] 该集对象数 = {cnt}（objs={(objs?.GetType().Name ?? "null")}）");
            }
        }
        catch (Exception ex)
        {
            log("  [提示] 检查已有部件几何失败: " + ex.Message);
        }

        return false;
    }

    /// <summary>
    /// 用 NX 自己的做法往已有部件几何里"追加"一个体（journal 实证）：
    ///   GeometrySet.ScCollector.ReplaceRules( new[]{ BodyDumbRule(已有体 + 新体) }, false )
    ///
    /// 为什么不用 AppendGeometrySet：
    ///   2026-12-14 在部件 38-A00 上实测：几何集里已有 Body 93236，
    ///   再 AppendGeometrySet(88708) → NX 抛「内部错误：内存访问违例」。
    ///   NX 自己的「选择部件」journal 用的是 Set 0 + ReplaceRules，从来不用 Append。
    /// </summary>
    private static bool TryAppendBodyByRule(Geometry geo, DisplayableObject target, Action<string> log)
    {
        try
        {
            NXOpen.Body? body = target as NXOpen.Body;
            if (body == null) return false;

            object? list = GetProp(geo, "GeometryList");
            object? set = list?.GetType().GetMethod("FindItem", new[] { typeof(int) })
                               ?.Invoke(list, new object[] { 0 });

            object? col = set == null ? null : GetProp(set, "ScCollector");
            if (col == null)
            {
                log("      [规则] 找不到 GeometrySet/ScCollector");
                return false;
            }

            // 集里已有的体 + 新选的体（没有就加）→ 用一个 BodyDumbRule 一起写回去
            var bodies = new List<NXOpen.Body>();
            try
            {
                object? objs = col.GetType().GetMethod("GetObjects", Type.EmptyTypes)
                                  ?.Invoke(col, null);

                if (objs is System.Collections.IEnumerable en)
                {
                    foreach (object? o in en)
                        if (o is NXOpen.Body b) bodies.Add(b);
                }
            }
            catch { }

            bool exists = false;
            foreach (NXOpen.Body b in bodies)
                if (Convert.ToInt64(b.Tag) == Convert.ToInt64(body.Tag)) { exists = true; break; }

            if (!exists) bodies.Add(body);

            Part work = Sess.Parts.Work;

            var opt = work.ScRuleFactory.CreateRuleOptions();
            opt.SetSelectedFromInactive(false);
            var rule = work.ScRuleFactory.CreateRuleBodyDumb(bodies.ToArray(), true, opt);
            opt.Dispose();

            col.GetType()
               .GetMethod("ReplaceRules", new[] { typeof(SelectionIntentRule[]), typeof(bool) })
               ?.Invoke(col, new object[] { new SelectionIntentRule[] { rule }, false });

            log($"      [规则] ReplaceRules 完成，体数 {bodies.Count}");
            return true;
        }
        catch (Exception ex)
        {
            log("      [规则] 失败: " + ex.Message);
            return false;
        }
    }


    /// <summary>
    /// 把选中的实体赋给几何组（通常是 WORKPIECE）的「部件几何」。
    /// 没有这一步工序就没有可加工对象，生成出来刀路长度为 0。
    ///
    /// </summary>
    private static void AssignBodyToGeometry(CAMSetup setup, NCGroup geomGroup, TaggedObject body,
                                             Tag blankTag, Tag checkTag, Action<string> log)
    {
        DisplayableObject? target = ResolveDisplayable(body, log);
        if (target == null) return;

        object? builder = null;
        Func<object>[] factories =
        {
            () => setup.CAMGroupCollection.CreateFeatureBasedGeomBuilder(geomGroup),
            () => setup.CAMGroupCollection.CreateMillGeomBuilder(geomGroup),
            () => setup.CAMGroupCollection.CreateMillAreaGeomBuilder(geomGroup),
            () => setup.CAMGroupCollection.CreateMillVolumeGeomBuilder(geomGroup)
        };

        foreach (Func<object> f in factories)
        {
            try
            {
                object b0 = f();
                if (b0 != null) { builder = b0; break; }
            }
            catch { }
        }

        if (builder == null)
        {
            log("  [警告] 找不到几何体 builder，部件几何未设置");
            return;
        }
        log($"  几何 builder: {builder.GetType().Name}");

        Geometry? geo = GetProp(builder, "PartGeometry") as Geometry;
        if (geo == null) geo = GetProp(builder, "Geometry") as Geometry;
        if (geo == null)
        {
            log("  [警告] 该 builder 没有 PartGeometry");
            return;
        }

        try
        {
            // ★ 模板必须传 null，不能用 geo.CreateGeometrySet()。
            //   实测对比（--test-exp geom0/geom1/geom2）：
            //     CreateGeometrySet() 做模板  → 关闭部件报「对象仍被引用」
            //     不 Destroy builder          → 关闭部件报「无效的OM对象」
            //     模板传 null                 → 关闭干净 ✓
            //   原因：CreateGeometrySet() 会在部件的几何列表里留下一个模板集，
            //   关闭时变成悬空引用，最终导致 NX 内存访问违例。
            //
            // ⚠️ 2026-12-14：如果部件几何里已经有这个体，再 Append 一次会抛
            //    「内部错误：内存访问违例」（部件 38-A00 上复现，12-02 也出现过）。
            //    所以先查有没有，有就跳过。
            // ★ 必须先 InitializeData(false)：NX 自己的 journal 就是这么做的
            //   （Record选部件.cs：PartGeometry.InitializeData(false) 然后才取 GeometryList）。
            //   不调的话 GeometryList 是空的（GeometryContains 查不到），
            //   往没初始化的几何 AppendGeometrySet 会抛「内存访问违例」。
            log("    [几何] 步骤1: PartGeometry.InitializeData 开始");
            geo.InitializeData(false);
            log("    [几何] 步骤1: PartGeometry.InitializeData 完成");

            bool has = GeometryContains(geo, target, log);
            log("    [几何] 步骤2: GeometryContains = " + has);

            if (has)
            {
                log($"  部件几何里已有该体，跳过重复添加（「{geomGroup.Name}」）");
            }
            else if (TryAppendBodyByRule(geo, target, log))
            {
                log($"  已把 {target.GetType().Name} 赋给「{geomGroup.Name}」的部件几何（规则方式）");
            }
            else
            {
                // 兜底：老方式（几何为空时可用；集里已有内容时 NX 会抛内存访问违例）
                geo.AppendGeometrySet(null, new DisplayableObject[] { target });
                log($"  已把 {target.GetType().Name} 赋给「{geomGroup.Name}」的部件几何");
            }
        }
        catch (Exception ex)
        {
            log("  [警告] 赋几何失败: " + ex.Message);
        }

        // 毛坯：型腔铣没有毛坯就没有材料可切，刀轨长度为 0
        AssignBlank(setup, builder, blankTag, log);

        // 检查体（避让几何）
        if (Convert.ToInt32(checkTag) != 0)
            AssignCheck(setup, builder, checkTag, log);

        try { builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null); }
        catch (Exception ex) { log("  [警告] 几何 builder 提交失败: " + ex.Message); }

        try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); }
        catch { }
    }

    /// <summary>
    /// 自动毛坯：用「自动块」方式按部件外形生成毛坯，四周各放 margin mm。
    /// 型腔铣没有毛坯就没有材料可切 → 刀轨长度为 0。
    /// </summary>
    private static void AssignBlank(CAMSetup setup, object builder, Tag blankTag, Action<string> log)
    {
        const double margin = 5.0;

        try
        {
            GeometryGroup? blank = GetProp(builder, "BlankGeometry") as GeometryGroup;
            if (blank == null)
            {
                log("  [警告] 该 builder 没有 BlankGeometry，毛坯未设置");
                return;
            }

            // NX journal 同样先 InitializeData(false) 再动毛坯的 GeometryList
            try
            {
                blank.GetType().GetMethod("InitializeData", new[] { typeof(bool) })
                     ?.Invoke(blank, new object[] { false });
            }
            catch { }

            blank.BlankToggleValue = true;

            // ---- 手动指定毛坯几体 ----
            if (Convert.ToInt32(blankTag) != 0)
            {
                TaggedObject? obj = null;
                try { obj = Sess.GetObjectManager().GetTaggedObject(blankTag); }
                catch { }

                DisplayableObject? target = obj == null ? null : ResolveDisplayable(obj, log);
                if (target != null && SetBlankFromGeometry(setup, blank, target, log))
                    return;

                log("  [提示] 手动毛坯设置失败，回退到自动块");
            }

            // ---- 自动块（默认）----
            blank.BlankDefinitionType = GeometryGroup.BlankDefinitionTypes.AutoBlock;

            blank.AutoBlockOffsetPositiveX = margin;
            blank.AutoBlockOffsetNegativeX = margin;
            blank.AutoBlockOffsetPositiveY = margin;
            blank.AutoBlockOffsetNegativeY = margin;
            blank.AutoBlockOffsetPositiveZ = margin;
            blank.AutoBlockOffsetNegativeZ = 0;      // 底面不放，避免切空气

            log($"  毛坯: 自动块，四周放 {margin}mm");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置毛坯失败: " + ex.Message);
        }
    }

    /// <summary>毛坯 = 手动指定的几何体（BlankDefinitionTypes.FromGeometry）</summary>
    private static bool SetBlankFromGeometry(CAMSetup setup, GeometryGroup blank,
                                             DisplayableObject target, Action<string> log)
    {
        try
        {
            blank.BlankDefinitionType = GeometryGroup.BlankDefinitionTypes.FromGeometry;

            object? list = GetProp(blank, "GeometryList");
            object? set = list?.GetType()
                               .GetMethod("FindItem", new[] { typeof(int) })
                               ?.Invoke(list, new object[] { 0 });

            object? collector = set == null ? null : GetProp(set, "ScCollector");
            if (collector == null)
            {
                log("  [警告] 毛坯几何集拿不到 ScCollector");
                return false;
            }

            Part work = Sess.Parts.Work;

            var opt = work.ScRuleFactory.CreateRuleOptions();
            opt.SetSelectedFromInactive(false);
            NXOpen.Body? body = target as NXOpen.Body;
            if (body == null)
            {
                log("  [提示] 选中的不是实体，毛坯改用自动块");
                return false;
            }

            var rule = work.ScRuleFactory.CreateRuleBodyDumb(new[] { body }, true, opt);
            opt.Dispose();

            collector.GetType()
                     .GetMethod("ReplaceRules", new[] { typeof(SelectionIntentRule[]), typeof(bool) })
                     ?.Invoke(collector, new object[] { new SelectionIntentRule[] { rule }, false });

            log("  毛坯: 手动指定几何体");
            return true;
        }
        catch (Exception ex)
        {
            log("  [警告] 手动毛坯失败: " + ex.Message);
            return false;
        }
    }

    /// <summary>检查体（避让几何）</summary>
    private static void AssignCheck(CAMSetup setup, object builder, Tag checkTag, Action<string> log)
    {
        try
        {
            TaggedObject? obj = null;
            try { obj = Sess.GetObjectManager().GetTaggedObject(checkTag); }
            catch { }

            if (obj == null) return;

            DisplayableObject? target = ResolveDisplayable(obj, log);
            if (target == null) return;

            Geometry? check = GetProp(builder, "CheckGeometry") as Geometry;
            if (check == null)
            {
                log("  [警告] 该 builder 没有 CheckGeometry，检查体未设置");
                return;
            }

            // 动 CheckGeometry 的几何集之前先 InitializeData（同 PartGeometry）
            check.InitializeData(false);

            check.AppendGeometrySet(null, new DisplayableObject[] { target });
            log("  检查体: 已设置");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置检查体失败: " + ex.Message);
        }
    }

    /// <summary>把选中的对象转成可加工几何（实体）；选到装配组件时取其第一个实体</summary>
    private static DisplayableObject? ResolveDisplayable(TaggedObject obj, Action<string> log)
    {
        if (obj is DisplayableObject d) return d;

        if (obj is NXOpen.Assemblies.Component comp)
        {
            try
            {
                MethodInfo? m = comp.GetType().GetMethod("GetBodies", Type.EmptyTypes);
                if (m != null)
                {
                    object? r = m.Invoke(comp, null);
                    if (r is Body[] bodies && bodies.Length > 0) return bodies[0];
                }
            }
            catch (Exception ex) { log("  [警告] 取组件实体失败: " + ex.Message); }
        }

        log($"  [警告] 选中的对象是 {obj.GetType().Name}，不是可加工实体，请在 NX 里选实体（Body）");
        return null;
    }

    /// <summary>
    /// 把界面参数写进工序。
    ///
    /// 用 UF 参数（UF_PARAM_set_double_value）而不是各类型 builder：
    ///   · UF 参数编号与工序类型无关，一套代码支持平面铣/型腔铣/等高/曲面轮廓
    ///   · builder 类型各异（PlanarMillingBuilder / CavityMillingBuilder …），逐个适配易出问题
    /// </summary>
    private static void ApplyParameters(NXOpen.CAM.Operation op, ToolpathSettings st, Action<string> log)
    {
        NXOpen.UF.UFSession uf = NxRemoting.Uf!;
        Tag tag = op.Tag;
        int ok = 0, fail = 0;

        void Set(int constId, double value, string name)
        {
            try
            {
                uf.Param.SetDoubleValue(tag, constId, value);
                ok++;
            }
            catch (Exception ex)
            {
                fail++;
                log($"  [警告] 设置{name}失败: {ex.Message}");
            }
        }

        log("应用切削参数 ...");

        Set(NXOpen.UF.UFConstants.UF_PARAM_STOCK_PART, (double)st.StockSide, "侧壁余量");
        Set(NXOpen.UF.UFConstants.UF_PARAM_STOCK_FLOOR, (double)st.StockFloor, "底面余量");
        Set(NXOpen.UF.UFConstants.UF_PARAM_STEPOVER_DIST, (double)st.Stepover, "步距");
        Set(NXOpen.UF.UFConstants.UF_PARAM_CUTLEV_DEPTH_PER_CUT, (double)st.DepthPerCut, "每刀深度");
        Set(NXOpen.UF.UFConstants.UF_PARAM_FEED_CUT, (double)st.FeedRate, "进给率");
        Set(NXOpen.UF.UFConstants.UF_PARAM_SPINDLE_RPM, (double)st.SpindleRpm, "主轴转速");

        // 打开「使用余量」「使用转速」开关，否则前面设的值可能不生效
        try { uf.Param.SetDoubleValue(tag, NXOpen.UF.UFConstants.UF_PARAM_STOCK_PART_USE, 1); } catch { }
        try { uf.Param.SetDoubleValue(tag, NXOpen.UF.UFConstants.UF_PARAM_SPINDLE_RPM_TOG, 1); } catch { }

        log($"  侧壁余量={(double)st.StockSide}  底面余量={(double)st.StockFloor}  步距={(double)st.Stepover}");
        log($"  每刀深={(double)st.DepthPerCut}  进给={(double)st.FeedRate}  转速={(double)st.SpindleRpm}");
        log($"  写入成功 {ok} 项" + (fail > 0 ? $"，失败 {fail} 项" : ""));
    }

    /// <summary>
    /// 平面铣：按 NX 原生结构建部件边界几何组（MILL_BND）。
    ///
    /// 依据 2026-12-27 的 Record边界特征.cs：
    ///   WORKPIECE
    ///     └── MILL_BND（FeatureGeometry）
    ///           ├── 部件边界（BoundarySet：Open / UserDefined / AppendCurves）
    ///           └── 底面（GeometryCiBuilder.FloorPlane）
    /// 工序随后挂在该几何组下（Create 的 parentGeometryGroup 传该组）。
    ///
    /// 返回建好的几何组；boundaryOk / floorOk 表示两项是否在组里写入成功。
    /// 任何一步失败都只记日志，让上层决定用工序自身写入兜底。
    /// </summary>
    private static NCGroup? CreatePlanarBoundaryGroup(CAMSetup setup, Part work, NCGroup workpiece,
        Tag[]? boundaryTags, Tag floorTag, Action<string> log,
        out bool boundaryOk, out bool floorOk)
    {
        boundaryOk = false;
        floorOk = false;
        NCGroup? group = null;
        MillBoundaryGeomBuilder? builder = null;

        try
        {
            group = setup.CAMGroupCollection.CreateGeometryWithUserName(
                workpiece, "mill_planar", "MILL_BND",
                NXOpen.CAM.NCGroupCollection.UseDefaultName.True,
                "MILL_BND", "Mill Bnd");
            if (group is not FeatureGeometry fg)
            {
                log($"  [警告] 新建的几何组类型是 {group.GetType().Name}，不是 FeatureGeometry，无法写边界");
                return group;
            }
            log($"  [平面铣] 已建部件边界几何组: {group.Name}（父组 {workpiece.Name}）");

            // ---- 1) 部件边界 ----
            if (boundaryTags != null && boundaryTags.Length > 0)
            {
                var curves = new List<NXObject>();
                foreach (Tag t in boundaryTags)
                {
                    TaggedObject? o = null;
                    try { o = Sess.GetObjectManager().GetTaggedObject(t); } catch { }
                    if (o is NXObject nx) curves.Add(nx);
                }

                if (curves.Count == 0)
                {
                    log("  [警告] 边界：Tag 没解析出曲线/边");
                }
                else
                {
                    // 取第一条边的起点作为 AppendCurves 的 pickPoint（录制件里也是单点 + 视图矩阵）
                    var pick = new Point3d(0, 0, 0);
                    if (curves[0] is Edge e0)
                    {
                        e0.GetVertices(out Point3d v1, out _);
                        pick = v1;
                    }
                    else
                    {
                        log($"  [警告] 第一条边界是 {curves[0].GetType().Name}，不是 Edge；pickPoint 用 (0,0,0)");
                    }

                    builder = setup.CAMGroupCollection.CreateMillBoundaryGeomBuilder(fg);
                    Boundary pb = builder.PartBoundary;
                    BoundarySetList list = pb.BoundaryList;
                    BoundarySet? bs = list.Length > 0 ? list.FindItem(0) : null;
                    if (bs == null)
                    {
                        bs = pb.CreateBoundarySet();
                        list.Append(bs);
                    }

                    // 边界平面：过第一条边起点、法向 +Z（平面铣默认刀轴）。
                    // 录制件里这个平面是用户选的顶面；这里用等价平面，不依赖额外选面。
                    Plane bPlane = work.Planes.CreatePlane(
                        pick, new Vector3d(0, 0, 1), SmartObject.UpdateOption.AfterModeling);
                    bs.Plane = bPlane;
                    bs.BoundaryType = BoundarySet.BoundaryTypes.Open;
                    bs.PlaneType = BoundarySet.PlaneTypes.UserDefined;
                    bs.ToolSide = BoundarySet.ToolSideTypes.InsideOrLeft;
                    bs.ToolPosition = BoundarySet.ToolPositionTypes.Contact;

                    // AppendCurves 第三参是视图矩阵（NXOpen 文档：the view matrix）
                    Matrix3x3 viewMatrix = work.ModelingViews.WorkView.Matrix;
                    bs.AppendCurves(curves.ToArray(), pick, viewMatrix);

                    int members = bs.BoundaryMemberList.Length;
                    if (members == 0)
                    {
                        log("  [警告] 部件边界 AppendCurves 后 BoundaryMemberList 仍为 0");
                    }
                    else
                    {
                        NXObject committed = builder.Commit();
                        if (committed is FeatureGeometry fgAfterBnd)
                        {
                            fg = fgAfterBnd;
                            group = fgAfterBnd;
                        }
                        builder.Destroy();
                        builder = null;
                        boundaryOk = true;
                        log($"  [平面铣] 部件边界已写入几何组: {curves.Count} 条 / {members} 段（开放 / 内侧 / 接触 / 用户定义平面 z={pick.Z}）");
                    }
                }
            }

            // ---- 2) 底面（写在同一个几何组的 GeometryCiBuilder 上）----
            if (Convert.ToInt32(floorTag) != 0)
            {
                if (!TryCreatePlaneFromFace(work, floorTag, log, out Plane? floor) || floor == null)
                {
                    log("  [警告] 部件边界几何组：底面平面未建出，底面交由工序自身写入兜底");
                }
                else
                {
                    builder = setup.CAMGroupCollection.CreateMillBoundaryGeomBuilder(fg);
                    builder.GeometryCiBuilder.FloorPlane = floor;
                    NXObject committed = builder.Commit();
                    if (committed is FeatureGeometry fgAfterFloor)
                    {
                        fg = fgAfterFloor;
                        group = fgAfterFloor;
                    }
                    builder.Destroy();
                    builder = null;

                    // 读回确认
                    builder = setup.CAMGroupCollection.CreateMillBoundaryGeomBuilder(fg);
                    bool readback = builder.GeometryCiBuilder.FloorPlane != null;
                    builder.Destroy();
                    builder = null;

                    if (readback)
                    {
                        floorOk = true;
                        log("  [平面铣] 底面已写入几何组并读回确认");
                    }
                    else
                    {
                        log("  [警告] 几何组 FloorPlane 写入后读回仍为 null，底面交由工序自身写入兜底");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [警告] 建平面铣部件边界几何组失败: {actual.GetType().Name}: {actual.Message}");
        }
        finally
        {
            if (builder != null)
            {
                try { builder.Destroy(); } catch { }
            }
        }

        return group;
    }

    /// <summary>
    /// 用底面 Face 建一个 Plane：AskFaceData 取平面点/法向。
    /// 平面铣的 GeometryCiBuilder.FloorPlane 和部件边界组都用这个入口。
    /// </summary>
    private static bool TryCreatePlaneFromFace(Part work, Tag faceTag, Action<string> log, out Plane? plane)
    {
        plane = null;
        try
        {
            if (Sess.GetObjectManager().GetTaggedObject(faceTag) is not Face face)
            {
                log("  [警告] 底面 Tag 没有解析成 Face");
                return false;
            }

            UFSession? uf = NxRemoting.Uf;
            if (uf == null)
            {
                log("  [警告] UFSession 未连接，无法读取底面平面数据");
                return false;
            }

            double[] point = new double[3];
            double[] dir = new double[3];
            double[] box = new double[6];
            uf.Modl.AskFaceData(face.Tag, out int faceType, point, dir, box,
                                out double radius, out double radData, out int normDir);

            log($"  [平面铣] 底面类型={face.SolidFaceType}，点=({point[0]}, {point[1]}, {point[2]})，" +
                $"法向=({dir[0]}, {dir[1]}, {dir[2]})");

            plane = work.Planes.CreatePlane(
                new Point3d(point[0], point[1], point[2]),
                new Vector3d(dir[0], dir[1], dir[2]),
                SmartObject.UpdateOption.AfterModeling);
            return true;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [警告] 读取/创建底面平面失败: {actual.GetType().Name}: {actual.Message}");
            return false;
        }
    }

    /// <summary>
    /// 平面铣：把选中的平面写入工序自身的 Geometry.FloorPlane（兜底路径）。
    /// CutAreaGeometry 在 PlanarMillingBuilder 上虽然可见，但 NX 2606 实测返回 null；
    /// FloorPlane 已用独立探针验证：读回非空，原失败工序生成了 144.00001016 mm 刀轨。
    /// </summary>
    private static bool AssignPlanarFloor(CAMSetup setup, Part work, ref NXOpen.CAM.Operation op,
                                          Tag floorTag, Action<string> log)
    {
        PlanarMillingBuilder? builder = null;
        try
        {
            if (!TryCreatePlaneFromFace(work, floorTag, log, out Plane? floor) || floor == null)
                return false;

            builder = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op);
            builder.Geometry.FloorPlane = floor;

            NXObject committed = builder.Commit();
            if (committed is NXOpen.CAM.Operation opAfter) op = opAfter;
            builder.Destroy();
            builder = null;

            // 不只相信 setter：重新打开 builder，确认 NX 真能读回底面。
            builder = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op);
            bool readback = builder.Geometry.FloorPlane != null;
            builder.Destroy();
            builder = null;

            if (!readback)
            {
                log("  [警告] FloorPlane 写入后读回仍为 null");
                return false;
            }

            log("  [平面铣] FloorPlane 已写入并读回确认");
            return true;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [警告] 写平面铣底面失败: {actual.GetType().Name}: {actual.Message}");
            return false;
        }
        finally
        {
            if (builder != null)
            {
                try { builder.Destroy(); } catch { }
            }
        }
    }

    /// <summary>
    /// 平面铣：把用户选的边/曲线写进「部件边界」(PartBoundary)。
    ///
    /// API（NX 2606，反射确认）：
    ///   PlanarMillingBuilder.PartBoundary → BoundaryPlanarMill
    ///   BoundaryPlanarMill.CreateBoundarySetPlanarMill() → BoundarySetPlanarMill
    ///   BoundarySet.AppendCurves(NXObject[] curves, Point3d pickPoint, Matrix3x3 matrix)
    ///   BoundaryPlanarMill.BoundaryList.Append(set)   ← 加进边界列表
    /// </summary>
    private static void AssignPlanarBoundary(CAMSetup setup, ref NXOpen.CAM.Operation op,
        Tag[] boundaryTags, Action<string> log)
    {
        object? builder = null;
        try { builder = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op); } catch { }
        if (builder == null)
        {
            log("  [警告] 取不到 PlanarMillingBuilder，边界未写入");
            return;
        }

        try
        {
            var curves = new List<NXObject>();
            foreach (Tag t in boundaryTags)
            {
                TaggedObject? o = null;
                try { o = Sess.GetObjectManager().GetTaggedObject(t); } catch { }
                if (o is NXObject nx) curves.Add(nx);
            }
            if (curves.Count == 0)
            {
                log("  [警告] 边界：Tag 没解析出曲线/边");
                return;
            }

            var pb = GetProp(builder, "PartBoundary") as BoundaryPlanarMill;
            if (pb == null)
            {
                log("  [警告] 平面铣没有 PartBoundary");
                return;
            }

            int before = pb.BoundaryList.Length;
            BoundarySetPlanarMill bs = pb.CreateBoundarySetPlanarMill();
            bs.BoundaryType = BoundarySet.BoundaryTypes.Open;
            bs.ToolSide = BoundarySet.ToolSideTypes.InsideOrLeft;
            bs.ToolPosition = BoundarySet.ToolPositionTypes.Contact;
            bs.PlaneType = BoundarySet.PlaneTypes.Automatic;

            // 拾取点：第一条边的中点
            var pick = new Point3d(0, 0, 0);
            if (curves[0] is Edge e)
            {
                e.GetVertices(out Point3d v1, out Point3d v2);
                pick = new Point3d((v1.X + v2.X) / 2, (v1.Y + v2.Y) / 2, (v1.Z + v2.Z) / 2);
            }
            var m = new Matrix3x3 { Xx = 1.0, Yy = 1.0, Zz = 1.0 };

            bs.AppendCurves(curves.ToArray(), pick, m);

            if (pb.BoundaryList.Length == before)
                pb.BoundaryList.Append(bs);

            object? committed = builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null);
            builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);
            if (committed is NXOpen.CAM.Operation opAfter) op = opAfter;

            log($"  [平面铣] 边界已写入：{curves.Count} 条曲线/边（开放 / 内侧 / 接触）");
        }
        catch (Exception ex)
        {
            log("  [警告] 写平面铣边界失败: " + ex.Message);
            try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); } catch { }
        }
    }

    /// <summary>
    /// 按「工序的类」取对应的 builder。
    /// 2026-12-20：平面铣的 CutAreaGeometry 取不到 → 怀疑「挨个试」的 factories 顺序
    /// 拿到了错误类型的 builder（NX 对类型不符的 op 不一定抛错），所以改成按类型直接取。
    /// </summary>
    private static object? CreateMillBuilderForOp(CAMSetup setup, NXOpen.CAM.Operation op, Action<string> log)
    {
        string tn = op.GetType().Name;
        try
        {
            object? b = tn switch
            {
                "PlanarMilling" => setup.CAMOperationCollection.CreatePlanarMillingBuilder(op),
                "CavityMilling" => setup.CAMOperationCollection.CreateCavityMillingBuilder(op),
                "ZLevelMilling" => setup.CAMOperationCollection.CreateZlevelMillingBuilder(op),
                "SurfaceContour" => setup.CAMOperationCollection.CreateSurfaceContourBuilder(op),
                "FaceMilling" => setup.CAMOperationCollection.CreateFaceMillingBuilder(op),
                "HoleDrilling" => setup.CAMOperationCollection.CreateHoleDrillingBuilder(op),
                _ => null
            };
            if (b != null)
            {
                log($"    [builder] {tn} → {b.GetType().Name}");
                return b;
            }
            log($"    [builder] 工序类 {tn} 没有按类型匹配的 builder，改挨个试");
        }
        catch (Exception ex)
        {
            log($"    [builder] 按类型 {tn} 取 builder 失败: {ex.Message}");
        }

        // 兜底：挨个试
        Func<object>[] factories =
        {
            () => setup.CAMOperationCollection.CreateCavityMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateZlevelMillingBuilder(op),
            () => setup.CAMOperationCollection.CreatePlanarMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateSurfaceContourBuilder(op),
            () => setup.CAMOperationCollection.CreateFaceMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateHoleDrillingBuilder(op)
        };
        foreach (Func<object> f in factories)
        {
            try
            {
                object b0 = f();
                if (b0 != null) { log($"    [builder] 挨个试得到 {b0.GetType().Name}"); return b0; }
            }
            catch { }
        }
        return null;
    }

    /// <summary>
    /// 把「切削面积」的多个集写到工序 builder 的 CutAreaGeometry 上。
    ///
    /// 已验证可行的做法（2026-12-03）：
    ///   var b = CreateXxxMillingBuilder(op);
    ///   b.CutAreaGeometry.InitializeData(false);
    ///   var list = b.CutAreaGeometry.GeometryList;
    ///
    ///   第 1 个集：直接把默认几何集替换成面规则
    ///   后续集  ：CreateGeometrySet + Append + ReplaceRules
    ///
    ///   b.Commit(); b.Destroy();
    ///
    /// 注意：**不要**改用 MILL_AREA 几何组（CreateMillAreaGeomBuilder），
    ///      那条路在 Remoting 环境下会报「无法加载 DLL libuginit」。
    /// </summary>
    private static void AssignCutAreaOnOp(CAMSetup setup, Part work, ref NXOpen.CAM.Operation op,
                                          List<Tag[]> faceSets, Action<string> log)
    {
        NXOpen.CAM.Operation opLocal = op;   // lambda 里不能用 ref 参数，先拷一份
        object? builder = CreateMillBuilderForOp(setup, opLocal, log);

        if (builder == null)
        {
            log("  [警告] 找不到该工序的 builder，切削面积未设置");
            return;
        }

        try
        {
            log("    [切削面积] 步骤1: 取 CutAreaGeometry");
            object? cutArea = GetProp(builder, "CutAreaGeometry", log);
            if (cutArea == null)
            {
                log("  [警告] 未能取得 CutAreaGeometry，底面/切削面积未设置");
                return;
            }

            log("    [切削面积] 步骤2: InitializeData");
            cutArea.GetType().GetMethod("InitializeData", new[] { typeof(bool) })
                   ?.Invoke(cutArea, new object[] { false });

            log("    [切削面积] 步骤3: 取 GeometryList");
            object? list = GetProp(cutArea, "GeometryList");
            if (list == null)
            {
                log("  [警告] 切削面积没有 GeometryList");
                return;
            }

            log("    [切削面积] 步骤4: 取 ScRuleFactory");
            var factory = work.ScRuleFactory;
            log("    [切削面积] 步骤5: 建 RuleOptions");
            var optProbe = factory.CreateRuleOptions();
            optProbe.Dispose();
            log("    [切削面积] 步骤6: ScRuleFactory 可用，继续");

            // ★ 首选：AppendGeometrySet —— 和「部件几何」同一条路（已验证可用），
            //   走这条就不碰 GeometrySetList / ScCollector / SelectionIntentRule，
            //   也就不会触发 libuginit 加载失败。
            try
            {
                int appended = 0;
                var omA = Sess.GetObjectManager();

                foreach (Tag[] group in faceSets)
                {
                    var objs = new List<DisplayableObject>();
                    string resolveErr = "";
                    foreach (Tag t in group)
                    {
                        try
                        {
                            object? o = omA.GetTaggedObject(t);
                            if (o is DisplayableObject d) objs.Add(d);
                            else if (o == null) resolveErr = "GetTaggedObject 返回 null";
                            else resolveErr = "类型是 " + o.GetType().Name + "（不是 DisplayableObject）";
                        }
                        catch (Exception exr) { resolveErr = "解析异常: " + exr.Message; }
                    }

                    log($"    [切削面积] 集解析: {objs.Count}/{group.Length} 个对象" +
                        (objs.Count > 0 ? $"，类型 {objs[0].GetType().Name}" : "") +
                        (resolveErr.Length > 0 ? $"，问题: {resolveErr}" : ""));

                    if (objs.Count == 0) continue;

                    cutArea.GetType()
                           .GetMethod("AppendGeometrySet",
                                      new[] { typeof(NXOpen.CAM.GeometrySet), typeof(DisplayableObject[]) })
                           ?.Invoke(cutArea, new object[] { null!, objs.ToArray() });

                    appended += objs.Count;
                    log($"    切削面积 集{appended}: {objs.Count} 个面");
                }

                object? committed1 = builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null);
                builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);
                if (committed1 is NXOpen.CAM.Operation opAfter) op = opAfter;

                log($"  已设置切削面积: {appended} 个面（AppendGeometrySet 方式）");
                return;
            }
            catch (Exception ex)
            {
                log("    [切削面积] AppendGeometrySet 方式失败，改用规则方式: " + ex.Message);
            }

            log("    [切削面积] 步骤7: 取 ObjectManager");
            var om = Sess.GetObjectManager();
            log("    [切削面积] 步骤8: ObjectManager 就绪");
            int setsDone = 0, facesDone = 0;

            for (int i = 0; i < faceSets.Count; i++)
            {
                log($"    [切削面积] 集{i + 1}: 开始解析 {faceSets[i].Length} 个面");
                var faces = new List<NXOpen.Face>();
                foreach (Tag t in faceSets[i])
                {
                    try
                    {
                        if (om.GetTaggedObject(t) is NXOpen.Face f) faces.Add(f);
                    }
                    catch { }
                }

                log($"    [切削面积] 集{i + 1}: 解析到 {faces.Count} 个面");
                if (faces.Count == 0) continue;

                object? set = null;

                if (i == 0)
                {
                    // 不用 FindItem（实测会触发 libuginit 加载失败），改用 GetContents()
                    try
                    {
                        object? arr = list.GetType().GetMethod("GetContents", Type.EmptyTypes)
                                          ?.Invoke(list, null);
                        if (arr is Array a && a.Length > 0) set = a.GetValue(0);
                    }
                    catch (Exception ex)
                    {
                        log("    [切削面积] GetContents 失败: " + ex.Message);
                    }
                }

                // 取不到（或第 2+ 个集）就新建一个集再追加
                if (set == null)
                {
                    try
                    {
                        set = cutArea.GetType().GetMethod("CreateGeometrySet", Type.EmptyTypes)
                                     ?.Invoke(cutArea, null);
                        if (set != null)
                            list.GetType().GetMethod("Append", new[] { set.GetType() })
                                ?.Invoke(list, new[] { set });

                        log($"    [切削面积] 新建几何集 #{i + 1}");
                    }
                    catch (Exception ex)
                    {
                        log("    [切削面积] 新建几何集失败: " + ex.Message);
                        set = null;
                    }
                }

                if (set == null) continue;

                log($"    [切削面积] 集{i + 1}: 建 FaceDumbRule（{faces.Count} 面）");
                var opt = work.ScRuleFactory.CreateRuleOptions();
                opt.SetSelectedFromInactive(false);
                var rule = work.ScRuleFactory.CreateRuleFaceDumb(faces.ToArray(), opt);
                opt.Dispose();
                log($"    [切削面积] 集{i + 1}: ReplaceRules");

                object? col = GetProp(set, "ScCollector");
                col?.GetType()
                   .GetMethod("ReplaceRules", new[] { typeof(SelectionIntentRule[]), typeof(bool) })
                   ?.Invoke(col, new object[] { new SelectionIntentRule[] { rule }, false });

                setsDone++;
                facesDone += faces.Count;
                log($"    切削面积 集{setsDone}: {faces.Count} 个面");
            }

            NXObject? committed = builder.GetType()
                                         .GetMethod("Commit", Type.EmptyTypes)
                                         ?.Invoke(builder, null) as NXObject;
            builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);
            if (committed is NXOpen.CAM.Operation opAfter2) op = opAfter2;

            log($"  已设置切削面积: {setsDone} 个集 / {facesDone} 个面");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置切削面积失败: " + ex.Message);
        }
    }

    /// <summary>
    /// 确保 WORKPIECE 下有一个 MILL_AREA 几何组，并把选中的面按「集」设成它的切削面积。
    ///
    /// NX 的真实结构（journal：Record切割面积创建创建.cs）：
    ///   WORKPIECE
    ///     └── MILL_AREA（几何组）
    ///           切削面积 = 集1(面...)、集2(面...)、…
    ///           └── 工序
    ///
    /// 第 1 个集用默认的 FindItem(0)，后续集用 CreateGeometrySet + Append
    /// （等价于 NX 里的「添加新集」）。
    /// </summary>
    private static NCGroup? EnsureMillArea(CAMSetup setup, NCGroup workpiece,
                                           List<Tag[]> faceSets, Action<string> log)
    {
        const string AreaName = "TRT_MILL_AREA";

        NCGroup? area = null;
        try
        {
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
            {
                if (o is NCGroup g && g.Name == AreaName) { area = g; break; }
            }
        }
        catch { }

        if (area == null)
        {
            try
            {
                area = setup.CAMGroupCollection.CreateGeometryWithUserName(
                    workpiece, "mill_contour", "MILL_AREA",
                    NXOpen.CAM.NCGroupCollection.UseDefaultName.False,
                    AreaName, "TRT Mill Area");

                log($"  已创建铣削区域组: {area.Name}（挂在 {workpiece.Name} 下）");
            }
            catch (Exception ex)
            {
                log("  [警告] 创建 MILL_AREA 组失败: " + ex.Message);
                return null;
            }
        }

        try
        {
            object builder = setup.CAMGroupCollection.CreateMillAreaGeomBuilder(area);

            object? cutArea = GetProp(builder, "CutAreaGeometry");
            if (cutArea == null)
            {
                log("  [警告] MILL_AREA 组没有 CutAreaGeometry");
                return area;
            }

            cutArea.GetType().GetMethod("InitializeData", new[] { typeof(bool) })
                   ?.Invoke(cutArea, new object[] { false });

            object? list = GetProp(cutArea, "GeometryList");
            if (list == null)
            {
                log("  [警告] 切削面积没有 GeometryList");
                return area;
            }

            Part work = Sess.Parts.Work;
            var om = Sess.GetObjectManager();

            int setsDone = 0, facesDone = 0;

            for (int i = 0; i < faceSets.Count; i++)
            {
                log($"    [切削面积] 集{i + 1}: 开始解析 {faceSets[i].Length} 个面");
                var faces = new List<NXOpen.Face>();
                foreach (Tag t in faceSets[i])
                {
                    try
                    {
                        if (om.GetTaggedObject(t) is NXOpen.Face f) faces.Add(f);
                    }
                    catch { }
                }

                log($"    [切削面积] 集{i + 1}: 解析到 {faces.Count} 个面");
                if (faces.Count == 0) continue;

                object? set;
                if (i == 0)
                {
                    set = list.GetType().GetMethod("FindItem", new[] { typeof(int) })
                               ?.Invoke(list, new object[] { 0 });
                }
                else
                {
                    set = cutArea.GetType().GetMethod("CreateGeometrySet", Type.EmptyTypes)
                                 ?.Invoke(cutArea, null);
                    if (set != null)
                    {
                        list.GetType().GetMethod("Append", new[] { set.GetType() })
                            ?.Invoke(list, new[] { set });
                    }
                }

                if (set == null) continue;

                log($"    [切削面积] 集{i + 1}: 建 FaceDumbRule（{faces.Count} 面）");
                var opt = work.ScRuleFactory.CreateRuleOptions();
                opt.SetSelectedFromInactive(false);
                var rule = work.ScRuleFactory.CreateRuleFaceDumb(faces.ToArray(), opt);
                opt.Dispose();
                log($"    [切削面积] 集{i + 1}: ReplaceRules");

                object? col = GetProp(set, "ScCollector");
                col?.GetType()
                   .GetMethod("ReplaceRules", new[] { typeof(SelectionIntentRule[]), typeof(bool) })
                   ?.Invoke(col, new object[] { new SelectionIntentRule[] { rule }, false });

                setsDone++;
                facesDone += faces.Count;
                log($"    切削面积 集{setsDone}: {faces.Count} 个面");
            }

            NXObject? committed = builder.GetType()
                                         .GetMethod("Commit", Type.EmptyTypes)
                                         ?.Invoke(builder, null) as NXObject;
            builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);

            if (committed is NCGroup ng) area = ng;

            log($"  已设置切削面积: {setsDone} 个集 / {facesDone} 个面（几何组 {AreaName}）");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置切削面积失败: " + ex.Message);
        }

        return area;
    }

    private static void ApplyFeedsAndDepth(CAMSetup setup, ref NXOpen.CAM.Operation op,
                                           ToolpathSettings st, Action<string> log)
    {
        NXOpen.CAM.Operation opLocal = op;   // lambda 里不能用 ref 参数，先拷一份
        object? builder = CreateMillBuilderForOp(setup, opLocal, log);

        if (builder == null)
        {
            // 没有专用 builder 的工序（如 MILL_USER 用户定义铣）：
            // 用 FeedsBuilder 设进给 / 主轴转速（2026-12-15 实测）
            bool fbOk = TryApplyFeedsBuilder(setup, ref op, st, log);
            log(fbOk
                ? "  [提示] 该工序无专用 builder（如 MILL_USER），已用 FeedsBuilder 设进给/转速"
                : "  [警告] 找不到该工序的 builder，每刀深度/进给率未设置");
            return;
        }

        log($"  工序 builder: {builder.GetType().Name}");

        // 每刀深度
        log(SetInheritableDouble(builder, "DepthPerCut", (double)st.DepthPerCut)
            ? "  每刀深度 已写入"
            : "  [警告] 该工序没有 DepthPerCut，每刀深度未设置");

        // 进给率
        bool feedOk = false;
        try
        {
            object? feeds = GetProp(builder, "FeedsBuilder");
            if (feeds != null)
            {
                object? cut = GetProp(feeds, "FeedCutBuilder");
                if (cut != null)
                {
                    PropertyInfo? vp = cut.GetType().GetProperty("Value");
                    if (vp != null && vp.CanWrite)
                    {
                        vp.SetValue(cut, (double)st.FeedRate);
                        feedOk = true;
                    }
                }
            }
        }
        catch (Exception ex) { log("  [警告] 设置进给异常: " + ex.Message); }

        log(feedOk ? "  进给率 已写入" : "  [警告] 进给率未设置成功");

        // 余量：走 builder.CutParameters，这样才能控制「使底面余量与侧面余量一致」开关
        object? cutParams = GetProp(builder, "CutParameters");
        if (cutParams != null)
        {
            bool same = st.FloorSameAsSide;

            bool sameOk = SetBoolProp(cutParams, "FloorSameAsPartStock", same);
            bool sideOk = SetInheritableDouble(cutParams, "PartStock", (double)st.StockSide);
            bool floorOk = same || SetInheritableDouble(cutParams, "FloorStock", (double)st.StockFloor);

            log($"  余量: 侧壁 {st.StockSide}  底面 {(same ? st.StockSide : st.StockFloor)}" +
                (same ? "  (底面与侧面一致)" : "") +
                ((sameOk && sideOk && floorOk) ? "" : "  [警告] 部分未写入"));
        }
        else
        {
            log("  [警告] 找不到 CutParameters，余量联动未设置");
        }

        // 切削深度：模式 + 值
        // 注意：界面上的「公共每刀切削深度」实际是 CutLevel.GlobalDepthPerCut，
        //       不是 builder.DepthPerCut（那个是个别属性，改了界面上看不出来）
        object? cutLevel = GetProp(builder, "CutLevel");
        if (cutLevel != null)
        {
            string depthEnum = MapCutDepthType(st.CutDepthType);
            bool typeOk, valueOk;

            if (cutLevel is NXOpen.CAM.CutLevelPlanar planarLevel)
            {
                // 平面铣的 CutLevel 是 CutLevelPlanar，类型枚举和基类不是同一个：
                // 用 CutLevel.Types 去写会类型不匹配（异常被 SetEnumProp 吞掉），
                // 界面上就一直停在「用户定义 0」。值也不是 GlobalDepthPerCut，
                // 而是 CommonDepth（界面上的「公共」深度）。
                typeOk = SetEnumProp(planarLevel, "CutLevelType",
                    typeof(NXOpen.CAM.CutLevelPlanar.Types), depthEnum);
                valueOk = SetInheritableDouble(planarLevel, "CommonDepth", (double)st.DepthPerCut);
            }
            else
            {
                typeOk = SetEnumProp(cutLevel, "CutLevelType",
                    typeof(NXOpen.CAM.CutLevel.Types), depthEnum);

                object? globalDepth = GetProp(cutLevel, "GlobalDepthPerCut");   // StepoverBuilder
                valueOk = false;
                if (globalDepth != null)
                {
                    SetEnumProp(globalDepth, "StepoverType",
                        typeof(NXOpen.CAM.StepoverBuilder.StepoverTypes), "Constant");
                    valueOk = SetInheritableDouble(globalDepth, "DistanceBuilder", (double)st.DepthPerCut);
                }
            }

            log($"  切削深度: {st.CutDepthType} ({depthEnum}) = {st.DepthPerCut}" +
                (typeOk && valueOk ? "" : "  [警告] 部分未写入"));
        }
        else
        {
            log("  [警告] 找不到 CutLevel，切削深度未设置");
        }

        // 切削模式（跟随部件 / 跟随周边 / 轮廓 / 往复 / 单向 / 摆线 / 同心往复）
        string patternEnum = MapCutPattern(st.CutPattern);
        object? cpBuilder = GetProp(builder, "CutPattern");
        if (cpBuilder != null && SetEnumProp(cpBuilder, "CutPattern",
                typeof(NXOpen.CAM.CutPatternBuilder.Types), patternEnum))
            log($"  切削模式: {st.CutPattern} ({patternEnum})");
        else
            log($"  [警告] 切削模式未设置（{st.CutPattern}）");

        // 步距：模式 + 值
        string stepEnum = MapStepoverType(st.StepoverType);
        object? soBuilder = GetProp(builder, "BndStepover");
        if (soBuilder != null &&
            SetEnumProp(soBuilder, "StepoverType", typeof(NXOpen.CAM.StepoverBuilder.StepoverTypes), stepEnum))
        {
            bool valueOk = stepEnum == "PercentToolFlat"
                ? SetInheritableDouble(soBuilder, "PercentToolFlatBuilder", (double)st.Stepover)
                : SetInheritableDouble(soBuilder, "DistanceBuilder", (double)st.Stepover);

            log($"  步距: {st.StepoverType} ({stepEnum}) = {st.Stepover}" + (valueOk ? "" : "  [警告] 值未写入"));
        }
        else
        {
            log($"  [警告] 步距设置未生效（{st.StepoverType}）");
        }

        try
        {
            object? committed = builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null);
            if (committed is NXOpen.CAM.Operation opAfter) op = opAfter;
        }
        catch (Exception ex) { log("  [警告] builder 提交失败: " + ex.Message); }

        try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); }
        catch { }
    }

    /// <summary>
    /// 用 FeedsBuilder 给「没有专用 builder」的工序（MILL_USER）设 进给 / 主轴转速。
    /// 实测 2026-12-15：MillUserDefinedBuilder 自身没有 FeedsBuilder 属性，
    /// 要走 CAMSetup.CreateFeedsBuilder([op]) → ObjectsFeedsBuilder.FeedsBuilder。
    /// </summary>
    private static bool TryApplyFeedsBuilder(CAMSetup setup, ref NXOpen.CAM.Operation op,
        ToolpathSettings st, Action<string> log)
    {
        try
        {
            NXOpen.CAM.ObjectsFeedsBuilder b0 = setup.CreateFeedsBuilder(new NXOpen.CAM.CAMObject[] { op });
            NXOpen.CAM.FeedsBuilder fb = b0.FeedsBuilder;

            NXOpen.CAM.InheritableFeedBuilder cut = fb.FeedCutBuilder;
            cut.Unit = NXOpen.CAM.FeedRateUnit.PerMinute;
            cut.Value = (double)st.FeedRate;

            fb.SpindleRpmToggle = 1;
            fb.SpindleRpmBuilder.Value = (double)st.SpindleRpm;

            NXObject committed = b0.Commit();
            b0.Destroy();
            if (committed is NXOpen.CAM.Operation opAfter) op = opAfter;

            log($"  进给={(double)st.FeedRate} mm/min  转速={(double)st.SpindleRpm} rpm（FeedsBuilder）");
            return true;
        }
        catch (Exception ex)
        {
            log("  [警告] FeedsBuilder 设置进给/转速失败: " + ex.Message);
            return false;
        }
    }

    private static bool SetEnumProp(object obj, string propName, Type enumType, string enumName)
    {
        try
        {
            PropertyInfo? p = obj.GetType().GetProperty(propName);
            if (p == null || !p.CanWrite) return false;

            object value = Enum.Parse(enumType, enumName);
            p.SetValue(obj, value);
            return true;
        }
        catch { return false; }
    }

    /// <summary>切削模式中文 → CutPatternBuilder.Types 枚举名</summary>
    private static string MapCutPattern(string cn) => cn switch
    {
        "跟随部件" => "FollowPart",
        "跟随周边" => "FollowPeriphery",
        "轮廓" => "Profile",
        "往复" => "ZigZag",
        "单向" => "Zig",
        "摆线" => "Trochoidal",
        "同心往复" => "ConcentricZigZag",
        _ => "FollowPart"
    };

    /// <summary>步距模式中文 → StepoverBuilder.StepoverTypes 枚举名</summary>
    private static string MapStepoverType(string cn) => cn switch
    {
        "恒定" => "Constant",
        "刀具百分比" => "PercentToolFlat",
        "残余高度" => "Scallop",
        _ => "Constant"
    };

    /// <summary>切削深度模式中文 → CutLevel.Types 枚举名</summary>
    private static string MapCutDepthType(string cn) => cn switch
    {
        "恒定" => "Constant",
        "最优化" => "Optimized",
        "仅底面" => "RangeBottom",
        _ => "Constant"
    };

    /// <summary>
    /// 当前正在使用的 NX 会话。
    ///
    /// 为什么不用 Sess：
    ///   在 Remoting 服务端调用静态 GetSession() 后，再调 GetObjectManager() /
    ///   Parts.Work 会报「无法加载 DLL libuginit」（实测 2026-12-03）。
    ///   而 OnPart 传进来的 session 参数一直可用，所以统一走它。
    /// </summary>
    private static Session _sess = null!;

    /// <summary>取当前会话（优先用 OnPart 传进来的那个）</summary>
    private static Session Sess
    {
        get { return _sess; }
    }

    private static object? GetProp(object o, string name, Action<string>? log = null)
    {
        try
        {
            PropertyInfo? p = o.GetType().GetProperty(name);
            return p?.GetValue(o);
        }
        catch (Exception ex)
        {
            if (log != null)
            {
                Exception actual = ex.InnerException ?? ex;
                log($"  [警告] 读取 {o.GetType().Name}.{name} 失败: {actual.GetType().Name}: {actual.Message}");
            }
            return null;
        }
    }

    private static bool SetBoolProp(object o, string propName, bool value)
    {
        try
        {
            PropertyInfo? p = o.GetType().GetProperty(propName);
            if (p == null || !p.CanWrite) return false;
            p.SetValue(o, value);
            return true;
        }
        catch { return false; }
    }

    /// <summary>设置形如 DepthPerCut 的 InheritableDoubleBuilder 属性值</summary>
    private static bool SetInheritableDouble(object builder, string propName, double value)
    {
        try
        {
            object? inner = GetProp(builder, propName);
            if (inner == null) return false;

            PropertyInfo? vp = inner.GetType().GetProperty("Value");
            if (vp == null || !vp.CanWrite) return false;

            vp.SetValue(inner, value);
            return true;
        }
        catch { return false; }
    }

    private static string NameOf(NCGroup? g)
    {
        if (g == null) return "(null)";
        string? n = g.Name;
        return string.IsNullOrEmpty(n) ? "(空)" : n;
    }

    /// <summary>
    /// 生成唯一的工序名。NX 要求工序名不能重复，
    /// 重名时自动追加 _1、_2 …
    /// </summary>
    private static string MakeUniqueName(CAMSetup setup, string baseName, Action<string> log)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (TaggedObject o in setup.CAMOperationCollection.ToArray())
            {
                if (o is NXOpen.CAM.Operation op && !string.IsNullOrEmpty(op.Name))
                    used.Add(op.Name);
            }
        }
        catch { }

        if (string.IsNullOrWhiteSpace(baseName)) baseName = "TRT_OP";

        if (!used.Contains(baseName)) return baseName;

        for (int i = 1; i < 1000; i++)
        {
            string cand = baseName + "_" + i;
            if (!used.Contains(cand))
            {
                log($"工序名 {baseName} 已存在，改用 {cand}");
                return cand;
            }
        }

        string fallback = baseName + "_" + DateTime.Now.ToString("HHmmss");
        log($"工序名冲突严重，改用 {fallback}");
        return fallback;
    }
}
