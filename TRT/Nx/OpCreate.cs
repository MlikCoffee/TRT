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
                              Tag[]? faceTags = null)
    {
        CAMSetup? setup = part.CAMSetup;
        if (setup == null)
        {
            log("[失败] 当前部件没有 CAM 设置（不是加工部件）");
            return false;
        }

        // ---- 自动挑选父组 ----
        NCGroup? program = null, method = null, millMethod = null, tool = null, geom = null;
        NCGroup? firstTool = null;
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
                firstTool ??= g;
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
                if (body != null) AssignBodyToGeometry(setup, geom, body, log);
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

        tool = ToolResolver.Resolve(setup, toolName, def, log) ?? firstTool;
        if (tool == null)
        {
            log("[失败] 没有可用刀具");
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
            tool ??= src.ParentMachineTool;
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

        // ---- 创建 ----
        string uniqueName = MakeUniqueName(setup, opName, log);

        NXOpen.CAM.Operation newOp;
        try
        {
            newOp = setup.CAMOperationCollection.Create(
                program!, method!, tool!, geom!,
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

        // ---- 应用切削参数 ----
        if (settings != null)
        {
            ApplyParameters(newOp, settings, log);
            ApplyFeedsAndDepth(setup, newOp, settings, log);
        }

        // ---- 切削区域（指定切削区域）----
        if (faceTags != null && faceTags.Length > 0)
            AssignCutArea(setup, part, newOp, faceTags, log);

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
    /// 把选中的实体赋给几何组（通常是 WORKPIECE）的「部件几何」。
    /// 没有这一步工序就没有可加工对象，生成出来刀路长度为 0。
    ///
    /// </summary>
    private static void AssignBodyToGeometry(CAMSetup setup, NCGroup geomGroup, TaggedObject body,
                                             Action<string> log)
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
            geo.AppendGeometrySet(null, new DisplayableObject[] { target });
            log($"  已把 {target.GetType().Name} 赋给「{geomGroup.Name}」的部件几何");
        }
        catch (Exception ex)
        {
            log("  [警告] 赋几何失败: " + ex.Message);
        }

        // 毛坯：型腔铣没有毛坯就没有材料可切，刀轨长度为 0
        AssignBlank(builder, log);

        try { builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null); }
        catch (Exception ex) { log("  [警告] 几何 builder 提交失败: " + ex.Message); }

        try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); }
        catch { }
    }

    /// <summary>
    /// 自动毛坯：用「自动块」方式按部件外形生成毛坯，四周各放 margin mm。
    /// 型腔铣没有毛坯就没有材料可切 → 刀轨长度为 0。
    /// </summary>
    private static void AssignBlank(object builder, Action<string> log)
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

            blank.BlankToggleValue = true;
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
    /// 设置「每刀深度」和「进给率」。
    ///
    /// 这两项 UF 参数索引对工序类型无效（输入索引无效），只能走具体 builder：
    /// 逐个尝试 Create*Builder 工厂方法，拿到非空的那个，
    /// 再用反射设 DepthPerCut / FeedsBuilder.FeedCutBuilder.Value。
    /// </summary>
    /// <summary>
    /// 把选中的面赋给工序的「切削区域」（NX 的「指定切削区域」）。
    ///
    /// 配方来自用户录制的 journal（Document\Record\Record选切削区域.cs）：
    ///
    ///     b.CutAreaGeometry.InitializeData(false);
    ///     var set  = (GeometrySet)b.CutAreaGeometry.GeometryList.FindItem(0);
    ///     var opt  = work.ScRuleFactory.CreateRuleOptions();
    ///     opt.SetSelectedFromInactive(false);
    ///     var rule = work.ScRuleFactory.CreateRuleFaceDumb(faces, opt);
    ///     opt.Dispose();
    ///     set.ScCollector.ReplaceRules(new SelectionIntentRule[] { rule }, false);
    ///     b.Commit(); b.Destroy();
    ///
    /// 注意：builder 必须用 Commit() 的返回值逻辑（这里不改对象本身，直接 Commit 即可）。
    /// </summary>
    private static void AssignCutArea(CAMSetup setup, Part work, NXOpen.CAM.Operation op,
                                      Tag[] faceTags, Action<string> log)
    {
        // ---- 解析面对象 ----
        var faces = new List<NXOpen.Face>();
        var om = NXOpen.Session.GetSession().GetObjectManager();

        foreach (Tag t in faceTags)
        {
            try
            {
                if (om.GetTaggedObject(t) is NXOpen.Face f) faces.Add(f);
            }
            catch { }
        }

        if (faces.Count == 0)
        {
            log("  [警告] 切削面积的面解析失败（可能不是面类型）");
            return;
        }

        // ---- 取 builder（按工序类型逐个尝试）----
        object? builder = null;
        Func<object>[] factories =
        {
            () => setup.CAMOperationCollection.CreateCavityMillingBuilder(op),
            () => setup.CAMOperationCollection.CreatePlanarMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateZlevelMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateSurfaceContourBuilder(op),
            () => setup.CAMOperationCollection.CreateFaceMillingBuilder(op)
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
            log("  [警告] 找不到该工序的 builder，切削面积未设置");
            return;
        }

        try
        {
            object? cutArea = GetProp(builder, "CutAreaGeometry");
            if (cutArea == null)
            {
                log("  [提示] 该工序类型没有「切削区域」（CutAreaGeometry），已跳过");
                return;
            }

            cutArea.GetType()
                   .GetMethod("InitializeData", new[] { typeof(bool) })
                   ?.Invoke(cutArea, new object[] { false });

            object? list = GetProp(cutArea, "GeometryList");
            if (list == null)
            {
                log("  [警告] 切削面积没有 GeometryList");
                return;
            }

            // ★ 关键：默认的第 0 个集合可能带「只收体」的限制，
            //   直接往里塞面会无效（实测：选完面工序里还是空的）。
            //   NX 自己的做法是——删掉默认集，新建一个，追加进去，再往新集里塞面。
            //   见 journal（Record选切削区域.cs）：
            //     geometrySetList.Erase(0, ObjectList.DeleteOption.Delete);
            //     var set = builder.CutAreaGeometry.CreateGeometrySet();
            //     geometrySetList.Append(set);
            try
            {
                list.GetType().GetMethod("Erase", new[] { typeof(int), typeof(NXOpen.ObjectList.DeleteOption) })
                    ?.Invoke(list, new object[] { 0, NXOpen.ObjectList.DeleteOption.Delete });
            }
            catch (Exception ex)
            {
                log("  [提示] 删除默认几何集失败（继续）: " + ex.Message);
            }

            object? set = cutArea.GetType()
                                 .GetMethod("CreateGeometrySet", Type.EmptyTypes)
                                 ?.Invoke(cutArea, null);

            if (set == null)
            {
                log("  [警告] 创建切削面积几何集失败");
                return;
            }

            try
            {
                list.GetType().GetMethod("Append", new[] { set.GetType() })
                    ?.Invoke(list, new[] { set });
            }
            catch (Exception ex)
            {
                log("  [提示] 追加几何集失败（继续）: " + ex.Message);
            }

            SelectionIntentRuleOptions opt = work.ScRuleFactory.CreateRuleOptions();
            opt.SetSelectedFromInactive(false);

            FaceDumbRule rule = work.ScRuleFactory.CreateRuleFaceDumb(faces.ToArray(), opt);
            opt.Dispose();

            object? collector = GetProp(set, "ScCollector");
            collector?.GetType()
                      .GetMethod("ReplaceRules", new[] { typeof(SelectionIntentRule[]), typeof(bool) })
                      ?.Invoke(collector, new object[] { new SelectionIntentRule[] { rule }, false });

            builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null);
            builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);

            log($"  已设置切削面积: {faces.Count} 个面");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置切削面积失败: " + ex.Message);
        }
    }

    private static void ApplyFeedsAndDepth(CAMSetup setup, NXOpen.CAM.Operation op,
                                           ToolpathSettings st, Action<string> log)
    {
        object? builder = null;
        Func<object>[] factories =
        {
            () => setup.CAMOperationCollection.CreateCavityMillingBuilder(op),
            () => setup.CAMOperationCollection.CreatePlanarMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateZlevelMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateSurfaceContourBuilder(op),
            () => setup.CAMOperationCollection.CreateFaceMillingBuilder(op),
            () => setup.CAMOperationCollection.CreateHoleDrillingBuilder(op)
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
            log("  [警告] 找不到该工序的 builder，每刀深度/进给率未设置");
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
            bool typeOk = SetEnumProp(cutLevel, "CutLevelType",
                typeof(NXOpen.CAM.CutLevel.Types), depthEnum);

            object? globalDepth = GetProp(cutLevel, "GlobalDepthPerCut");   // StepoverBuilder
            bool valueOk = false;
            if (globalDepth != null)
            {
                SetEnumProp(globalDepth, "StepoverType",
                    typeof(NXOpen.CAM.StepoverBuilder.StepoverTypes), "Constant");
                valueOk = SetInheritableDouble(globalDepth, "DistanceBuilder", (double)st.DepthPerCut);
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

        try { builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null); }
        catch (Exception ex) { log("  [警告] builder 提交失败: " + ex.Message); }

        try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); }
        catch { }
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

    private static object? GetProp(object o, string name)
    {
        try
        {
            PropertyInfo? p = o.GetType().GetProperty(name);
            return p?.GetValue(o);
        }
        catch { return null; }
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
