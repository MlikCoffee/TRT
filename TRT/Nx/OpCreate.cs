using System.Globalization;
using System.Reflection;
using System.Text;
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
    /// <summary>
    /// 最近一次 OnPart 失败的具体原因（成功时为空）。
    /// 界面弹窗用它，不再列出“可能是刀具找不到”这种笼统猜测。
    /// </summary>
    public static string LastFailure { get; private set; } = "";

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
    Tag floorTag = default,
    Tag topTag = default,
                              Tag[]? trajectoryTags = null)
    {
        _sess = session;    // 后面所有方法统一用这个，别用静态 GetSession()
        LastFailure = "";

        CAMSetup? setup = part.CAMSetup;
        if (setup == null)
        {
            LastFailure = "当前部件没有 CAM 设置（不是加工部件）";
            log("[失败] " + LastFailure);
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
            LastFailure = $"找不到刀具「{toolName}」：刀具库和 NX 部件里都没有这把刀";
            log($"[失败] {LastFailure}——已停止，不会自动换刀（防止撞机）");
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
            LastFailure = "父组不全（程序组 / 方法组 / 刀具 / 几何体 有缺失）";
            log("[失败] " + LastFailure + "。当前部件里的组：");
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
            {
                if (o is NCGroup g)
                    log($"    [{g.GetType().Name}] {g.Name}");
            }
            return false;
        }

        if (NameOf(tool) == "NONE")
            log("⚠ 刀具组为 NONE，刀路可能为空");

        // ---- 切削区域：建一个 MILL_AREA 几何组，工序挂在它下面 ----
        // NX 的真实结构（journal 实证：Record切割面积创建创建.cs）：
        //   WORKPIECE
        //     └── MILL_AREA（几何组，切削区域存在这里）
        //           └── 工序
        // 所以切削区域不是设在工序 builder 上，而是设在几何组上。
        // ---- 创建 ----
        string uniqueName = MakeUniqueName(setup, opName, log);
        // 平面铣专用几何（边界/底面）只允许用于 PLANAR_MILL；全功能加工轨迹边只允许用于全功能加工。
        // 调用方（尤其 UI 切换类型后）可能残留上一类型的 Tag，这里按类型重新过滤，避免把
        // 平面铣底面写到型腔铣/等高上（实测报错“平面铣底面未设置（FloorPlane 写入/读回失败）”）。
        bool isPlanarMill = typeName == "mill_planar" && subtypeName == "PLANAR_MILL";
        bool isFullFeatured = (typeName == "TRT" && subtypeName == "FULL-FEATURED_MACHINING")
            || typeName == "generic_motion" || subtypeName == "MILL_USER";
        bool hasStalePlanar = (boundaryTags != null && boundaryTags.Length > 0)
            || Convert.ToInt32(floorTag) != 0;
        bool hasBoundary = isPlanarMill && boundaryTags != null && boundaryTags.Length > 0;
        bool hasFloor = isPlanarMill && Convert.ToInt32(floorTag) != 0;
        bool hasTop = isPlanarMill && Convert.ToInt32(topTag) != 0;
        bool hasTrajectory = isFullFeatured && trajectoryTags != null && trajectoryTags.Length > 0;
        bool hasCutSets = faceSets != null && faceSets.Count > 0;
        if (!isPlanarMill && hasStalePlanar)
            log("[忽略] 当前工序不是平面铣，忽略遗留的边界/底面选择（切换类型残留）");
        if (!isFullFeatured && trajectoryTags != null && trajectoryTags.Length > 0)
            log("[忽略] 当前工序不是全功能加工，忽略遗留的轨迹边选择");
        if (isPlanarMill && hasCutSets)
            log("[忽略] 平面铣不使用切削区域，忽略遗留的切削区域选择");

        // ---- 全功能加工选边：离散成工序属性快照（不再建 MILL_BND / 几何组） ----
        // 工序直接挂 WORKPIECE；选中的边/曲线在创建前离散成 MCS XY 点列，工序创建后
        // 写入 TRT_TRAJ_COUNT / TRT_TRAJ_i / TRT_TRAJ_INFO，UDOP 生成时再读。
        // v1 只验证 MCS=WCS（恒等）；非恒等直接失败，避免按错误坐标生成。
        List<string>? trajPaths = null;
        int trajPoints = 0;
        string trajMcsName = "";
        if (hasTrajectory)
        {
            log($"[轨迹] 选边 → 工序属性快照（{trajectoryTags!.Length} 条边/曲线） ...");
            if (!TryBuildTrajectorySnapshot(setup, trajectoryTags!, log,
                    out trajPaths, out trajPoints, out trajMcsName))
            {
                LastFailure = "选边轨迹离散/属性快照生成失败（详见日志）";
                log("[失败] " + LastFailure + "——已停止，不会退回试验线");
                return false;
            }
        }
        NCGroup opGeom = geom!;

        NXOpen.CAM.Operation newOp;
        try
        {
            newOp = setup.CAMOperationCollection.Create(
                program!, method!, tool!, opGeom,
                typeName, subtypeName,
                NXOpen.CAM.OperationCollection.UseDefaultName.False,
                uniqueName);

            log($"[成功] 已创建工序: {newOp.Name}  ({newOp.GetType().Name})");
            if (hasTrajectory)
            {
                string pgName = "";
                try { pgName = newOp.ParentGeometry?.Name ?? ""; } catch { }
                log($"[轨迹] 工序父几何组: {pgName}（直接挂 WORKPIECE，无额外几何组）");
            }
        }
        catch (Exception ex)
        {
            LastFailure = "创建工序失败：" + ex.Message;
            log("[失败] " + LastFailure);
            log($"       typeName={typeName}, subtypeName={subtypeName}");
            return false;
        }

        // ---- 全功能加工（MillUserDefined，TRT 模板 / 兜底 generic_motion MILL_USER 都算）：设退出名 → UDOP DLL ----
        if (newOp is NXOpen.CAM.MillUserDefined)
        {
            try
            {
                NXOpen.CAM.MillUserDefinedBuilder ub =
                    setup.CAMOperationCollection.CreateMillUserDefinedBuilder(newOp);
                ub.EnvVarName = "TRT_UDOP";
                NXObject res = ub.Commit();   // Commit 返回值必须接住
                ub.Destroy();
                if (res is NXOpen.CAM.Operation opAfter) newOp = opAfter;
                log("[成功] 全功能加工：CAM API 退出名 = TRT_UDOP");
            }
            catch (Exception ex)
            {
                log("[警告] 全功能加工设退出名失败: " + ex.Message);
            }

            if (settings != null) WriteMillUserAttributes(newOp, settings, log);

            if (hasTrajectory && trajPaths != null)
            {
                string toolSide = settings?.ToolSide ?? "开";
                if (!WriteTrajectoryAttributes(newOp, trajPaths, trajPoints, trajMcsName, toolSide, log))
                {
                    LastFailure = "轨迹属性快照写入工序属性失败（详见日志）";
                    log("[失败] " + LastFailure + "——已停止，不生成刀路");
                    return false;
                }
            }
        }

        // ---- 切削区域（写在工序的 CutAreaGeometry 上）----
        // 注意：不要走 MILL_AREA 几何组那条路（CreateMillAreaGeomBuilder 会报
        //      「无法加载 DLL libuginit」，实测 2026-12-03）。
        if (hasCutSets && !isPlanarMill)
            AssignCutAreaOnOp(setup, part, ref newOp, faceSets!, log);

        // ---- 平面铣：底面（面）→ Geometry.FloorPlane ----
        if (hasFloor)
        {
            log("[平面铣] 底面：写入 Geometry.FloorPlane ...");
            if (!AssignPlanarFloor(setup, part, ref newOp, floorTag, log))
            {
                LastFailure = "平面铣底面未设置（FloorPlane 写入/读回失败）";
                log("[失败] " + LastFailure + "——已停止，不生成空刀路");
                return false;
            }
        }

        // ---- 平面铣：边界（曲线/边）→ 工序自己的 PartBoundary ----
        // 实际用法：工序直接挂 WORKPIECE，在「指定部件边界」里选边；
        // 不需要在导航器里另建 MILL_BND 几何组（那是录制时的另一条流程）。
        if (hasBoundary && !AssignPlanarBoundary(setup, part, ref newOp, boundaryTags!,
                settings?.ToolSide ?? "开", topTag, log))
        {
            LastFailure = "平面铣部件边界未设置（PartBoundary 写入/读回失败）";
            log("[失败] " + LastFailure + "——已停止，不生成空刀路");
            return false;
        }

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

        // 平面铣：ApplyFeedsAndDepth 里设置切削层/步距时，NX 2606 可能把边界集的顶面 Plane 重置
        // （实测：步距类型=刀具百分比时 Plane 变回底面 Z → 顶底重合，只有一层）。
        // 在最终生成前重设顶面 Plane。
        if (isPlanarMill && hasBoundary && Convert.ToInt32(topTag) != 0)
        {
            if (!EnsurePlanarTopPlane(setup, part, ref newOp, topTag, log))
                log("  [警告] 顶面平面最终重设失败，分层可能不生效");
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
            LastFailure = "生成刀路异常：" + ex.Message;
            log("[失败] " + LastFailure);
            return false;
        }

        // ---- 结果 ----
        // 注意：Remoting 下不能 foreach CAMMoveCollection，改用刀轨长度判断
        double len = -1;
        try { len = newOp.GetToolpathLength(); } catch { }

        log($"刀轨长度: {len}");
        try { log($"工序状态: {newOp.GetStatus()}"); } catch { }

        bool ok = len > 0;
        if (!ok)
        {
            string hint;
            if (typeName == "mill_planar")
                hint = "（平面铣：检查边界、底面、切削模式）";
            else if (subtypeName == "CAVITY_MILL" || subtypeName.StartsWith("ZLEVEL", StringComparison.Ordinal))
                hint = "（型腔铣 / 等高：检查毛坯、切削层/深度）";
            else if (newOp is NXOpen.CAM.MillUserDefined)
                hint = "（全功能加工：检查 UDOP 输出）";
            else
                hint = "";
            string status = "";
            try { status = newOp.GetStatus().ToString(); } catch { }
            LastFailure = $"刀路为空：工序 {newOp.Name} 已创建，刀具「{toolName}」已找到，但刀轨长度为 0{hint}。工序状态={status}";
            log("  [原因] " + LastFailure);
        }
        log(ok ? "[成功] 刀路已生成" : "❌ 刀路为空（几何或参数未设置）");
        return ok;
    }

    private const double TrajChordTol = 0.05;
    private const double TrajAngleTol = 0.1;
    private const double TrajStepTol = 0.0;
    private const int MaxTrajAttributeChars = 30000;
    private const double McsIdentityTol = 1e-6;

    /// <summary>
    /// 选边 → 轨迹属性快照（v1）。
    /// 离散为 MCS XY 点列（4 位小数），返回每段的 "x,y;x,y;..." 字符串。
    /// v1 只接受 MCS=WCS（恒等）；非恒等直接失败（MCS 换算放 v1.5）。
    /// 失败返回 false（调用方停止，不退回试验线）。
    /// </summary>
    private static bool TryBuildTrajectorySnapshot(CAMSetup setup, Tag[] edgeTags, Action<string> log,
        out List<string> paths, out int totalPoints, out string mcsName)
    {
        paths = new List<string>();
        totalPoints = 0;
        mcsName = "";

        UFSession? uf = NxRemoting.Uf;
        if (uf == null)
        {
            log("  [失败] UFSession 未连接，无法离散轨迹边");
            return false;
        }

        WorkpieceInfo info = WorkpieceReader.Read(Sess, setup, log);
        if (!info.HasMcs)
        {
            log("  [失败] 读不到 WORKPIECE 的 MCS，无法生成轨迹快照：" + info.McsText);
            return false;
        }
        mcsName = info.McsName ?? "";
        if (!IsIdentityMcs(info))
        {
            log("  [失败] v1 只支持 MCS=WCS（恒等），当前 " + info.McsText + "；非恒等换算放到 v1.5。");
            return false;
        }
        log($"  [轨迹] MCS={info.McsName}（恒等，按 MCS XY 存快照）");

        int index = 0;
        foreach (Tag t in edgeTags)
        {
            TaggedObject? o = null;
            try { o = Sess.GetObjectManager().GetTaggedObject(t); } catch { }
            NXObject? nx = o as NXObject;
            if (nx == null || (!(nx is Edge) && !(nx is Curve)))
            {
                log($"  [警告] 轨迹边 tag={Convert.ToInt32(t)} 不是边/曲线，已跳过");
                continue;
            }

            int num = 0;
            double[]? pts = null;
            try { uf.Modl.AskCurvePoints(nx.Tag, TrajChordTol, TrajAngleTol, TrajStepTol, out num, out pts); }
            catch (Exception ex)
            {
                Exception actual = ex.InnerException ?? ex;
                log($"  [警告] 轨迹边 #{t} 离散失败，已跳过: {actual.Message}");
                continue;
            }
            if (pts == null || num < 2)
            {
                log($"  [警告] 轨迹边 #{t} 离散点不足 2 个，已跳过");
                continue;
            }

            var sb = new StringBuilder(num * 18);
            int used = 0;
            for (int k = 0; k < num; k++)
            {
                double[] m = info.ToMcs(pts[k * 3], pts[k * 3 + 1], pts[k * 3 + 2]);
                if (k > 0) sb.Append(';');
                sb.Append(m[0].ToString("0.####", CultureInfo.InvariantCulture));
                sb.Append(',');
                sb.Append(m[1].ToString("0.####", CultureInfo.InvariantCulture));
                used++;
            }

            if (sb.Length > MaxTrajAttributeChars)
            {
                log($"  [失败] 轨迹边 #{t} 离散后点列过长（{used} 点，{sb.Length} 字符，上限 {MaxTrajAttributeChars}）；"
                    + "长点列分块尚未实现，v1 暂不支持。");
                return false;
            }

            index++;
            paths.Add(sb.ToString());
            totalPoints += used;
            double length = -1;
            if (nx is Edge ee) { try { length = ee.GetLength(); } catch { } }
            log($"    段 {index}: {nx.GetType().Name} #{nx.Tag}"
                + (length >= 0 ? $" 长 {length:0.###}" : "")
                + $" → {used} 点，{sb.Length} 字符");
        }

        if (paths.Count == 0)
        {
            log("  [失败] 没有离散出有效的轨迹点列（至少需要 1 条 >=2 点的边/曲线）");
            return false;
        }

        log($"  [轨迹] 属性快照已准备: {paths.Count} 段 / {totalPoints} 点，坐标=MCS");
        return true;
    }

    private static bool IsIdentityMcs(WorkpieceInfo info)
    {
        double[] o = info.McsOrigin, x = info.McsXAxis, y = info.McsYAxis, z = info.McsZAxis;
        return Near(o[0], 0) && Near(o[1], 0) && Near(o[2], 0)
            && Near(x[0], 1) && Near(x[1], 0) && Near(x[2], 0)
            && Near(y[0], 0) && Near(y[1], 1) && Near(y[2], 0)
            && Near(z[0], 0) && Near(z[1], 0) && Near(z[2], 1);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= McsIdentityTol;

    /// <summary>
    /// 轨迹快照 → 工序属性：TRT_TRAJ_COUNT / TRT_TRAJ_i / TRT_TRAJ_INFO。
    /// 写后回读确认；失败返回 false，不生成刀路。
    /// </summary>
    private static bool WriteTrajectoryAttributes(NXOpen.CAM.Operation op, List<string> paths,
        int totalPoints, string mcsName, string toolSide, Action<string> log)
    {
        try
        {
            string info = "TRT OpCreate v1; paths=" + paths.Count.ToString(CultureInfo.InvariantCulture)
                + "; points=" + totalPoints.ToString(CultureInfo.InvariantCulture)
                + "; coords=MCS"
                + "; toolSide=" + toolSide
                + (string.IsNullOrWhiteSpace(mcsName) ? "" : "; mcs=" + mcsName);
            int oldCount = 0;
            try { oldCount = op.GetIntegerAttribute("TRT_TRAJ_COUNT"); } catch { }

#pragma warning disable CS0618   // 旧 SetAttribute / GetIntegerAttribute 是测通的那套属性接口
            for (int i = paths.Count; i < oldCount; i++)
            {
                try
                {
                    op.DeleteAttributeByTypeAndTitle(NXOpen.NXObject.AttributeType.String,
                        "TRT_TRAJ_" + i.ToString(CultureInfo.InvariantCulture));
                }
                catch { }
            }
            op.SetAttribute("TRT_TRAJ_COUNT", paths.Count);
            for (int i = 0; i < paths.Count; i++)
                op.SetAttribute("TRT_TRAJ_" + i.ToString(CultureInfo.InvariantCulture), paths[i]);
            op.SetAttribute("TRT_TRAJ_INFO", info);
            op.SetAttribute("TRT_TOOL_SIDE", toolSide);
#pragma warning restore CS0618

            int readCount = -1;
            try { readCount = op.GetIntegerAttribute("TRT_TRAJ_COUNT"); } catch { }
            if (readCount != paths.Count)
            {
                log($"  [失败] 轨迹属性回读不一致: 写入 {paths.Count} 段，读到 {readCount} 段");
                return false;
            }
            string first = "";
            try { first = op.GetStringAttribute("TRT_TRAJ_0") ?? ""; } catch { }
            log($"  [轨迹] 工序属性快照已写入: TRT_TRAJ_COUNT={readCount} 段 / {totalPoints} 点"
                + $"；刀具侧={toolSide}；TRT_TRAJ_0 长度={first.Length} 字符；INFO={info}");
            return true;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [失败] 写轨迹属性快照失败: {actual.GetType().Name}: {actual.Message}");
            return false;
        }
    }

    /// <summary>
    /// 读回已有原生工序（平面铣/型腔铣/等高轮廓铣）当前的非切削参数。
    /// 用于「修改已有工序的非切削参数」入口：先读回填界面，用户改完再写回。
    /// </summary>
    public static NativeNonCutting.Values? ReadNonCutting(CAMSetup setup, NXOpen.CAM.Operation op,
        Action<string> log)
    {
        object? builder = CreateMillBuilderForOp(setup, op, log);
        if (builder == null)
        {
            log("[失败] 打不开该工序的原生 builder");
            return null;
        }
        try
        {
            return NativeNonCutting.Read(builder, log);
        }
        finally
        {
            try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); } catch { }
        }
    }

    /// <summary>
    /// 修改“已有”原生工序（平面铣 / 型腔铣 / 等高轮廓铣）的非切削参数并重新生成刀路。
    ///
    /// 与新建流程的区别：工序已存在，只改 NonCuttingBuilder，不动几何/切削参数。
    /// 只支持原生模板（有 NonCuttingBuilder）；全功能加工（MILL_USER）的非切削参数存在
    /// TRT 属性里，本方法不处理（另议）。
    /// </summary>
    public static bool ApplyNonCuttingToExisting(CAMSetup setup, NXOpen.CAM.Operation op,
        ToolpathSettings st, Action<string> log, bool regenerate = true)
    {
        LastFailure = "";
        object? builder = CreateMillBuilderForOp(setup, op, log);
        if (builder == null)
        {
            LastFailure = "打不开该工序的原生 builder（不是平面铣/型腔铣/等高轮廓铣？）";
            log("[失败] " + LastFailure);
            return false;
        }
        if (!NativeNonCutting.AppliesTo(builder))
        {
            LastFailure = "该工序没有原生非切削参数（只有平面铣/型腔铣/等高轮廓铣支持）";
            log("[失败] " + LastFailure);
            try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); } catch { }
            return false;
        }

        try
        {
            log($"[修改已有工序] {op.Name}（{op.GetType().Name}）：写入非切削参数 ...");
            NativeNonCutting.Apply(builder, st, log);

            object? committed = builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null);
            NXOpen.CAM.Operation opAfter = committed as NXOpen.CAM.Operation ?? op;
            try { builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); } catch { }
            builder = null;

            if (!regenerate)
            {
                log($"[修改已有工序] {opAfter.Name} 非切削参数已写入（未生成刀路）");
                return true;
            }

            log("正在重新生成刀路 ...");
            setup.GenerateToolPath(new NXOpen.CAM.CAMObject[] { opAfter });
            double len = 0;
            try { len = opAfter.GetToolpathLength(); } catch { }
            log($"[修改已有工序] {opAfter.Name} 已重新生成刀路，长度={len.ToString("0.####", CultureInfo.InvariantCulture)}");
            return true;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            LastFailure = "写回非切削参数/重新生成失败：" + actual.Message;
            log("[失败] " + LastFailure);
            try { builder?.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null); } catch { }
            return false;
        }
    }

    /// <summary>
    /// B 新工序（MILL_USER）自己的参数 → 工序属性；Generate 时 udop() 读。
    ///   · 试验 DLL 现有：TRT_LEN / TRT_STEP / TRT_PASSES
    ///   · 新增切削层：TRT_Z_MODE / TRT_Z_VALUES（绝对）/ TRT_Z0 / TRT_ZSTEP / TRT_ZCOUNT（增量）
    ///   · v1.5（契约）：TRT_PLAN_VERSION=2（Integer）+ 旧进退刀参数 / 进给（Real，0=沿用 NX）；
    ///   · v3（非切削移动-v3 契约）：TRT_PLAN_VERSION=3 + TRT_ENGAGE_* / TRT_RETRACT_*（类型中文 / 单位 TOOL_PERCENT|MM / 数值 double）；
    ///     旧 v2 属性继续用旧字段默认值写，保持 v2 兼容；老工序没有 TRT_PLAN_VERSION → UDOP 按 v1 处理（本方法只负责新工序）。
    /// </summary>
    private static void WriteMillUserAttributes(NXOpen.CAM.Operation op, ToolpathSettings st, Action<string> log)
    {
        try
        {
            string zMode = st.ZMode == "增量" ? "INC" : "ABS";
            string zValues = string.IsNullOrWhiteSpace(st.ZValues) ? "0" : st.ZValues.Trim();
            string zTerm = (st.ZTerm ?? "").Trim();   // 全功能加工增量：Z 终止（留空=沿用 起始+每层深度+层数）
            string process = st.ProcessType == "增材" ? "ADDITIVE"
                : (st.ProcessType == "焊接" ? "WELDING" : "MILL");
            string pattern = string.IsNullOrWhiteSpace(st.CutPattern) ? "轮廓" : st.CutPattern.Trim();
            string stepType = string.IsNullOrWhiteSpace(st.StepoverType) ? "恒定" : st.StepoverType.Trim();
            string closedEntry = string.IsNullOrWhiteSpace(st.ClosedEntry) ? "螺旋" : st.ClosedEntry.Trim();
            string openEntry = string.IsNullOrWhiteSpace(st.OpenEntry) ? "圆弧" : st.OpenEntry.Trim();

            // v3（NX 风格进退刀，契约 §4）：显示值兜底 + 单位统一成属性值 TOOL_PERCENT / MM
            string engageClosed = string.IsNullOrWhiteSpace(st.EngageClosed) ? "螺旋" : st.EngageClosed.Trim();
            string engageOpen = string.IsNullOrWhiteSpace(st.EngageOpen) ? "圆弧" : st.EngageOpen.Trim();
            string engageHeightFrom = string.IsNullOrWhiteSpace(st.EngageHeightFrom) ? "前一层" : st.EngageHeightFrom.Trim();
            string retractType = string.IsNullOrWhiteSpace(st.RetractType) ? "与进刀相同" : st.RetractType.Trim();
            string retractFinalType = string.IsNullOrWhiteSpace(st.RetractFinalType) ? "与退刀相同" : st.RetractFinalType.Trim();
            string helixDiameterUnit = UnitToAttr(st.EngageHelixDiameterUnit, "TOOL_PERCENT");
            string engageArcRadiusUnit = UnitToAttr(st.EngageArcRadiusUnit, "TOOL_PERCENT");
            string engageLeadLengthUnit = UnitToAttr(st.EngageLeadLengthUnit, "MM");
            string retractLengthUnit = UnitToAttr(st.RetractLengthUnit, "MM");
            string retractArcRadiusUnit = UnitToAttr(st.RetractArcRadiusUnit, "TOOL_PERCENT");

#pragma warning disable CS0618   // 旧 SetAttribute / GetRealAttribute 是测通的那套属性接口；UDOP 用同名读取
            // v3 契约：TRT_PLAN_VERSION 为 Integer，字面量 3 走 SetAttribute(string, int) 重载
            op.SetAttribute("TRT_PLAN_VERSION", 3);
            op.SetAttribute("TRT_PROCESS", process);
            op.SetAttribute("TRT_LEN", 20.0);
            op.SetAttribute("TRT_STEP", (double)st.Stepover);
            op.SetAttribute("TRT_PASSES", 1);
            op.SetAttribute("TRT_Z_MODE", zMode);
            op.SetAttribute("TRT_Z_VALUES", zValues);
            op.SetAttribute("TRT_Z0", (double)st.Z0);
            op.SetAttribute("TRT_ZSTEP", (double)st.ZStep);
            op.SetAttribute("TRT_ZCOUNT", st.ZCount);
            op.SetAttribute("TRT_Z_TERM", zTerm);
            op.SetAttribute("TRT_PATTERN", pattern);
            op.SetAttribute("TRT_STEPOVER_TYPE", stepType);
            // 径向分层（附加刀路）：只对「轮廓」生效；其它切削模式一律 0 道（防止残留值进生成）。
            int radialPasses = (pattern == "轮廓") ? Math.Max(0, st.RadialPassCount) : 0;
            string radialDir = st.RadialDirection == "右" ? "右" : "左";
            op.SetAttribute("TRT_RADIAL_PASSES", radialPasses);
            op.SetAttribute("TRT_RADIAL_STEP", (double)st.RadialStep);
            op.SetAttribute("TRT_RADIAL_DIR", radialDir);
            op.SetAttribute("TRT_CLOSED_ENTRY", closedEntry);
            op.SetAttribute("TRT_OPEN_ENTRY", openEntry);
            // v1.5 旧进退刀参数与进给（全部 Real/double；进给 0 = 沿用 NX 工序进给；v2 兼容，继续写）
            op.SetAttribute("TRT_SAFE_CLEARANCE", (double)st.SafeClearance);
            op.SetAttribute("TRT_HELIX_RADIUS", (double)st.HelixRadius);
            op.SetAttribute("TRT_HELIX_PITCH", (double)st.HelixPitch);
            op.SetAttribute("TRT_RAMP_ANGLE", (double)st.RampAngleDeg);
            op.SetAttribute("TRT_ARC_RADIUS", (double)st.ArcRadius);
            op.SetAttribute("TRT_LEAD_IN_LENGTH", (double)st.LeadInLength);
            op.SetAttribute("TRT_CUT_FEED", (double)st.FeedRate);
            op.SetAttribute("TRT_PLUNGE_FEED", (double)st.PlungeFeed);
            op.SetAttribute("TRT_LEAD_FEED", (double)st.LeadFeed);
            // v3 NX 风格进退刀（契约 §4：类型字符串写中文选项文本，单位写 TOOL_PERCENT / MM，数值 double）
            op.SetAttribute("TRT_ENGAGE_CLOSED", engageClosed);
            op.SetAttribute("TRT_ENGAGE_OPEN", engageOpen);
            op.SetAttribute("TRT_ENGAGE_HELIX_DIAMETER", (double)st.EngageHelixDiameter);
            op.SetAttribute("TRT_ENGAGE_HELIX_DIAMETER_UNIT", helixDiameterUnit);
            op.SetAttribute("TRT_ENGAGE_RAMP_ANGLE", (double)st.EngageRampAngle);
            op.SetAttribute("TRT_ENGAGE_HEIGHT", (double)st.EngageHeight);
            op.SetAttribute("TRT_ENGAGE_HEIGHT_FROM", engageHeightFrom);
            op.SetAttribute("TRT_ENGAGE_ARC_RADIUS", (double)st.EngageArcRadius);
            op.SetAttribute("TRT_ENGAGE_ARC_RADIUS_UNIT", engageArcRadiusUnit);
            op.SetAttribute("TRT_ENGAGE_ARC_ANGLE", (double)st.EngageArcAngle);
            op.SetAttribute("TRT_ENGAGE_LEAD_LENGTH", (double)st.EngageLeadLength);
            op.SetAttribute("TRT_ENGAGE_LEAD_LENGTH_UNIT", engageLeadLengthUnit);
            op.SetAttribute("TRT_RETRACT_TYPE", retractType);
            op.SetAttribute("TRT_RETRACT_FINAL_TYPE", retractFinalType);
            op.SetAttribute("TRT_RETRACT_LENGTH", (double)st.RetractLength);
            op.SetAttribute("TRT_RETRACT_LENGTH_UNIT", retractLengthUnit);
            op.SetAttribute("TRT_RETRACT_ARC_RADIUS", (double)st.RetractArcRadius);
            op.SetAttribute("TRT_RETRACT_ARC_RADIUS_UNIT", retractArcRadiusUnit);
            op.SetAttribute("TRT_RETRACT_ARC_ANGLE", (double)st.RetractArcAngle);
#pragma warning restore CS0618

            string zDesc = zMode == "INC"
                ? $"INC 起始Z={st.Z0} 每层={st.ZStep} 层数={st.ZCount}"
                : $"ABS Z=[{zValues}]";
            log($"  UDOP 参数已写工序属性: TRT_PLAN_VERSION=3 TRT_PROCESS={process} TRT_PATTERN={pattern} TRT_STEPOVER_TYPE={stepType}"
                + $" TRT_CLOSED_ENTRY={closedEntry} TRT_OPEN_ENTRY={openEntry} TRT_LEN=20 TRT_STEP={st.Stepover} TRT_PASSES=1；{zDesc}");
            log($"  UDOP v1.5 旧进退刀参数（继续写，v2 兼容）: TRT_SAFE_CLEARANCE={st.SafeClearance} TRT_HELIX_RADIUS={st.HelixRadius} TRT_HELIX_PITCH={st.HelixPitch}"
                + $" TRT_RAMP_ANGLE={st.RampAngleDeg} TRT_ARC_RADIUS={st.ArcRadius} TRT_LEAD_IN_LENGTH={st.LeadInLength}"
                + $" TRT_CUT_FEED={st.FeedRate} TRT_PLUNGE_FEED={st.PlungeFeed}(0=沿用NX) TRT_LEAD_FEED={st.LeadFeed}(0=沿用NX)");
            log($"  UDOP v3 进退刀参数（NX 风格）: TRT_ENGAGE_CLOSED={engageClosed} TRT_ENGAGE_OPEN={engageOpen}"
                + $" TRT_ENGAGE_HELIX_DIAMETER={st.EngageHelixDiameter}({helixDiameterUnit}) TRT_ENGAGE_RAMP_ANGLE={st.EngageRampAngle}"
                + $" TRT_ENGAGE_HEIGHT={st.EngageHeight} TRT_ENGAGE_HEIGHT_FROM={engageHeightFrom}"
                + $" TRT_ENGAGE_ARC_RADIUS={st.EngageArcRadius}({engageArcRadiusUnit}) TRT_ENGAGE_ARC_ANGLE={st.EngageArcAngle}"
                + $" TRT_ENGAGE_LEAD_LENGTH={st.EngageLeadLength}({engageLeadLengthUnit})");
            log($"  UDOP v3 退刀参数: TRT_RETRACT_TYPE={retractType} TRT_RETRACT_FINAL_TYPE={retractFinalType}"
                + $" TRT_RETRACT_LENGTH={st.RetractLength}({retractLengthUnit})"
                + $" TRT_RETRACT_ARC_RADIUS={st.RetractArcRadius}({retractArcRadiusUnit}) TRT_RETRACT_ARC_ANGLE={st.RetractArcAngle}");
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [警告] 写 UDOP 工序属性失败: {actual.GetType().Name}: {actual.Message}");
        }
    }

    /// <summary>
    /// 单位值统一成契约 §4 的属性值："TOOL_PERCENT" / "MM"。
    /// 兼容 ToolpathSettings 默认值（TOOL_PERCENT / MM）与界面显示值（刀具% / mm）；空/不识别用 fallback。
    /// </summary>
    private static string UnitToAttr(string? unit, string fallback)
    {
        string s = (unit ?? "").Trim();
        if (s.Length == 0) return fallback;
        if (s.Equals("MM", StringComparison.OrdinalIgnoreCase) || s == "mm" || s == "毫米") return "MM";
        if (s.Equals("TOOL_PERCENT", StringComparison.OrdinalIgnoreCase) || s.Equals("ToolPercent", StringComparison.OrdinalIgnoreCase)
            || s == "刀具%" || s == "%") return "TOOL_PERCENT";
        return fallback;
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

        // ---- 先判断 WORKPIECE 是否已经有这个部件几何 / 毛坯 ----
        // 2026-12-29 用户实测：UI 创建工序时每次都会重新建一次毛坯并显示出来。
        // UI 会把 WORKPIECE 的第一个实体作为 bodyTag 传进来，于是每次都走
        // AssignBodyToGeometry → AssignBlank；这里如果没识别到已有毛坯，就会写自动块/打开显示。
        // 先用已验证的只读读取（WorkpieceReader）判断：已有部件 + 已有毛坯、且用户没有手选
        // 毛坯/检查体时，整个几何 builder 都不建、不 Commit，原样沿用（不改毛坯、不改显示）。
        bool manualBlank = Convert.ToInt32(blankTag) != 0;
        bool manualCheck = Convert.ToInt32(checkTag) != 0;
        bool existingBlank = false;
        string existingBlankKind = "";
        try
        {
            WorkpieceInfo existing = WorkpieceReader.Read(Sess, setup, log);
            bool alreadyInPart = false;
            foreach (Body b in existing.Bodies)
            {
                if (Convert.ToInt32(b.Tag) == Convert.ToInt32(target.Tag)) { alreadyInPart = true; break; }
            }
            existingBlank = existing.HasBlank;
            existingBlankKind = existing.BlankKind;
            if (alreadyInPart && existingBlank && !manualBlank && !manualCheck)
            {
                log($"  沿用 WORKPIECE 已有部件几何与毛坯（{existingBlankKind}）；不重建几何/毛坯、不改显示。");
                return;
            }
        }
        catch (Exception ex)
        {
            log("  [警告] 读取 WORKPIECE 已有几何/毛坯失败（继续原流程）: " + ex.Message);
        }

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

        // 毛坯：已有毛坯（且用户没手选新毛坯）就原样沿用，不重建、不改显示；
        // 型腔铣没有毛坯就没有材料可切，刀轨长度为 0，只有确实没有毛坯时才走自动块。
        if (existingBlank && !manualBlank)
        {
            log($"  毛坯: 沿用 WORKPIECE 已有毛坯（{existingBlankKind}）；不重建、不改显示");
        }
        else
        {
            AssignBlank(setup, builder, blankTag, log);
        }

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

            // ---- 手动指定毛坯几何体 ----
            if (Convert.ToInt32(blankTag) != 0)
            {
                blank.BlankToggleValue = false;   // 默认隐藏毛坯，避免遮挡视图

                TaggedObject? obj = null;
                try { obj = Sess.GetObjectManager().GetTaggedObject(blankTag); }
                catch { }

                DisplayableObject? target = obj == null ? null : ResolveDisplayable(obj, log);
                if (target != null && SetBlankFromGeometry(setup, blank, target, log))
                    return;

                log("  [提示] 手动毛坯设置失败，回退到自动块");
            }
            else if (WorkpieceReader.HasExistingBlank(blank, out string existingKind, out int existingCount))
            {
                // 没手选毛坯：WORKPIECE 已有毛坯就沿用（用户已有部件+毛坯），
                // 不要再用自动块把人家原来的毛坯覆盖掉。
                // 也不要去动 BlankToggleValue：用户原来毛坯是显示还是隐藏，保持原样。
                log($"  毛坯: 沿用 WORKPIECE 已有毛坯（{existingKind}" +
                    (existingCount > 0 ? $"，{existingCount} 个对象" : "") + "）");
                return;
            }

            // ---- 自动块（只有手动、已有都没有时才建）----
            blank.BlankToggleValue = false;        // 默认隐藏毛坯，避免遮挡视图；BlankToggleValue 只是显示开关
            blank.BlankDefinitionType = GeometryGroup.BlankDefinitionTypes.AutoBlock;

            blank.AutoBlockOffsetPositiveX = margin;
            blank.AutoBlockOffsetNegativeX = margin;
            blank.AutoBlockOffsetPositiveY = margin;
            blank.AutoBlockOffsetNegativeY = margin;
            blank.AutoBlockOffsetPositiveZ = margin;
            blank.AutoBlockOffsetNegativeZ = 0;      // 底面不放，避免切空气

            log($"  毛坯: 自动块，四周放 {margin}mm（默认隐藏）");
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

            log("  毛坯: 手动指定几何体（默认隐藏）");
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
    /// 平面铣顶部平面“最终重设”：在切削层/步距等参数写完之后、生成之前再写一次顶面 Plane。
    /// NX 2606 实测：步距类型=刀具百分比时，设置步距会把边界集的 Plane 重置（读回 Z=底面 Z）→ 分层失效只剩一层。
    /// </summary>
    private static bool EnsurePlanarTopPlane(CAMSetup setup, Part work, ref NXOpen.CAM.Operation op,
        Tag topTag, Action<string> log)
    {
        PlanarMillingBuilder? builder = null;
        try
        {
            builder = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op);
            BoundaryPlanarMill pb = builder.PartBoundary;
            if (pb == null || pb.BoundaryList.Length == 0) return true;
            BoundarySet? bs = pb.BoundaryList.FindItem(0);
            if (bs == null) return true;
            if (!TryCreatePlaneFromFace(work, topTag, log, out Plane? topPlane) || topPlane == null)
                return false;
            bs.Plane = topPlane;
            bs.PlaneType = BoundarySet.PlaneTypes.UserDefined;
            NXObject committed = builder.Commit();
            if (committed is NXOpen.CAM.Operation opAfter) op = opAfter;
            builder.Destroy();
            builder = null;
            log("  [平面铣] 顶面平面已在最终提交前重设（避免步距/切削层设置重置边界平面）");
            return true;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [警告] 顶面平面最终重设失败: {actual.GetType().Name}: {actual.Message}");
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
    /// 平面铣：把用户选的边/曲线写进工序自己的「部件边界」(PartBoundary)。
    ///
    /// 实际用法是「平面铣 → 指定部件边界 → 选边」：
    /// 工序直接挂 WORKPIECE，边界存在工序的 PartBoundary 里；
    /// 不需要在导航器另建 MILL_BND 几何组（录制件里那条是手工建组的另一条流程）。
    ///
    /// 对应 NXOpen：
    ///   PlanarMillingBuilder.PartBoundary → BoundaryPlanarMill
    ///   PartBoundary.BoundaryList.FindItem(0)（没有才建）
    ///   BoundarySet：Open / 平面=Automatic
    ///   AppendCurves(curves, 第一条边的起点, WorkView.Matrix)
    ///   刀具侧（“刀具位置”）设在边界成员上：BoundaryMemberSetPlanarMill.ToolPosition
    ///   （录制实证：ToolPosition=0 为“对中”；平面铣成员刀具位置 On=0 / Left=1 / Right=2）
    /// </summary>
    private static bool AssignPlanarBoundary(CAMSetup setup, Part work, ref NXOpen.CAM.Operation op,
        Tag[] boundaryTags, string toolSide, Tag topTag, Action<string> log)
    {
        PlanarMillingBuilder? builder = null;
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
                return false;
            }

            builder = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op);
            BoundaryPlanarMill pb = builder.PartBoundary;
            if (pb == null)
            {
                log("  [警告] 平面铣没有 PartBoundary");
                return false;
            }

            BoundarySetList list = pb.BoundaryList;
            BoundarySet? bs = list.Length > 0 ? list.FindItem(0) : null;
            if (bs == null)
            {
                bs = pb.CreateBoundarySetPlanarMill();
                list.Append(bs);
            }

            bs.BoundaryType = BoundarySet.BoundaryTypes.Open;
            string side = (toolSide ?? "").Trim();
            // 刀具侧（NX 2606 实测/用户反馈）：
            //   · 集合级 BoundarySet.ToolSide 管 左/右 （InsideOrLeft / OutsideOrRight）
            //   · 成员级 BoundaryMemberSetPlanarMill.ToolPosition 管 对中/相切（0=On 对中，1=Contact 相切）
            //   集合级属性要在 AppendCurves 之前设（AppendCurves 后设会报“试图使用不活动的对象”）。
            bool toRight = side == "右侧";
            bool toCenter = side == "开";
            bs.ToolSide = toRight
                ? BoundarySet.ToolSideTypes.OutsideOrRight
                : BoundarySet.ToolSideTypes.InsideOrLeft;
            string sideEnumText = bs.ToolSide.ToString();   // Commit 后 bs 失效，提前取字符串供日志用

            // 顶部平面（刀路 Z 顶点）：
            //   NX 平面铣没有独立的 “TopPlane” 属性——顶面是通过**部件边界的“平面: 指定”**
            //   给出的（BoundarySet.Plane + PlaneType=UserDefined）；底面则是 Geometry.FloorPlane。
            //   两者分开 + 恒定每刀深度，NX 才能自动分层（用户录制件 Record底面和顶面.cs 实证：
            //   边界平面=顶面 Z50、FloorPlane=底面 Z0、CommonDepth=1 → 50 层）。
            //   不指定顶面时保持 Automatic（顶面由 NX 自动取，可能与底面重合 → 只有一层）。
            bool hasTop = Convert.ToInt32(topTag) != 0;
            if (hasTop)
            {
                if (TryCreatePlaneFromFace(work, topTag, log, out Plane? topPlane) && topPlane != null)
                {
                    // 顺序对齐用户录制件：先赋 Plane，再赋 PlaneType=UserDefined
                    bs.Plane = topPlane;
                    bs.PlaneType = BoundarySet.PlaneTypes.UserDefined;
                    log("  [平面铣] 顶部平面已指定（边界集 Plane=UserDefined）→ 可与底面分层");
                }
                else
                {
                    log("  [警告] 顶面创建失败，顶部平面回退为自动");
                    bs.PlaneType = BoundarySet.PlaneTypes.Automatic;
                }
            }
            else
            {
                bs.PlaneType = BoundarySet.PlaneTypes.Automatic;
            }

            // 第一条边的起点 + 当前视图矩阵（录制件 / NXOpen 文档：pickPoint + view matrix）
            var pick = new Point3d(0, 0, 0);
            if (curves[0] is Edge e)
            {
                e.GetVertices(out Point3d v1, out _);
                pick = v1;
            }
            Matrix3x3 viewMatrix = Sess.Parts.Work.ModelingViews.WorkView.Matrix;
            bs.AppendCurves(curves.ToArray(), pick, viewMatrix);

            int members = bs.BoundaryMemberList.Length;
            if (members == 0)
            {
                log("  [警告] 部件边界 AppendCurves 后 BoundaryMemberList 仍为 0");
                return false;
            }

            // 成员级 ToolPosition：对中(0)/相切(1)；左/右已由上面集合级 ToolSide 决定。
            int toolPosition = toCenter ? 0 : 1;
            for (int m = 0; m < members; m++)
            {
                if (bs.BoundaryMemberList.FindItem(m) is BoundaryMemberSetPlanarMill bm)
                    bm.ToolPosition = toolPosition;
            }

            NXObject committed = builder.Commit();
            if (committed is NXOpen.CAM.Operation opAfter) op = opAfter;
            builder.Destroy();
            builder = null;

            // 读回确认：NX 真把边界挂到了工序的 PartBoundary 上
            builder = setup.CAMOperationCollection.CreatePlanarMillingBuilder(op);
            int count = builder.PartBoundary.BoundaryList.Length;
            bool hasMember = false;
            if (count > 0)
            {
                BoundarySet? rb = builder.PartBoundary.BoundaryList.FindItem(0);
                hasMember = rb != null && rb.BoundaryMemberList.Length > 0;
            }
            builder.Destroy();
            builder = null;

            if (!hasMember)
            {
                log($"  [警告] 工序 PartBoundary 读回异常：BoundaryList={count}");
                return false;
            }

            log($"  [平面铣] 部件边界已写入工序: {curves.Count} 条曲线 / {members} 段"
                + $"（开放 / 刀具侧={side}（{sideEnumText}）/ 刀具位置={(toCenter ? "On 对中" : "Contact 相切")} / 自动平面），读回确认");
            return true;
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log($"  [警告] 写平面铣边界失败: {actual.GetType().Name}: {actual.Message}");
            try
            {
                string detail = actual.ToString().Replace("\r", "").Replace("\n", " | ");
                log("    detail: " + detail.Substring(0, Math.Min(700, detail.Length)));
            }
            catch { }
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
    /// 把「切削区域」的多个集写到工序 builder 的 CutAreaGeometry 上。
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
            log("  [警告] 找不到该工序的 builder，切削区域未设置");
            return;
        }

        try
        {
            log("    [切削区域] 步骤1: 取 CutAreaGeometry");
            object? cutArea = GetProp(builder, "CutAreaGeometry", log);
            if (cutArea == null)
            {
                log("  [警告] 未能取得 CutAreaGeometry，底面/切削区域未设置");
                return;
            }

            log("    [切削区域] 步骤2: InitializeData");
            cutArea.GetType().GetMethod("InitializeData", new[] { typeof(bool) })
                   ?.Invoke(cutArea, new object[] { false });

            log("    [切削区域] 步骤3: 取 GeometryList");
            object? list = GetProp(cutArea, "GeometryList");
            if (list == null)
            {
                log("  [警告] 切削区域没有 GeometryList");
                return;
            }

            log("    [切削区域] 步骤4: 取 ScRuleFactory");
            var factory = work.ScRuleFactory;
            log("    [切削区域] 步骤5: 建 RuleOptions");
            var optProbe = factory.CreateRuleOptions();
            optProbe.Dispose();
            log("    [切削区域] 步骤6: ScRuleFactory 可用，继续");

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

                    log($"    [切削区域] 集解析: {objs.Count}/{group.Length} 个对象" +
                        (objs.Count > 0 ? $"，类型 {objs[0].GetType().Name}" : "") +
                        (resolveErr.Length > 0 ? $"，问题: {resolveErr}" : ""));

                    if (objs.Count == 0) continue;

                    cutArea.GetType()
                           .GetMethod("AppendGeometrySet",
                                      new[] { typeof(NXOpen.CAM.GeometrySet), typeof(DisplayableObject[]) })
                           ?.Invoke(cutArea, new object[] { null!, objs.ToArray() });

                    appended += objs.Count;
                    log($"    切削区域 集{appended}: {objs.Count} 个面");
                }

                object? committed1 = builder.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(builder, null);
                builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);
                if (committed1 is NXOpen.CAM.Operation opAfter) op = opAfter;

                log($"  已设置切削区域: {appended} 个面（AppendGeometrySet 方式）");
                return;
            }
            catch (Exception ex)
            {
                log("    [切削区域] AppendGeometrySet 不支持面，自动改用规则方式（" + ex.Message + "）");
            }

            log("    [切削区域] 步骤7: 取 ObjectManager");
            var om = Sess.GetObjectManager();
            log("    [切削区域] 步骤8: ObjectManager 就绪");
            int setsDone = 0, facesDone = 0;

            for (int i = 0; i < faceSets.Count; i++)
            {
                log($"    [切削区域] 集{i + 1}: 开始解析 {faceSets[i].Length} 个面");
                var faces = new List<NXOpen.Face>();
                foreach (Tag t in faceSets[i])
                {
                    try
                    {
                        if (om.GetTaggedObject(t) is NXOpen.Face f) faces.Add(f);
                    }
                    catch { }
                }

                log($"    [切削区域] 集{i + 1}: 解析到 {faces.Count} 个面");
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
                        log("    [切削区域] GetContents 失败: " + ex.Message);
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

                        log($"    [切削区域] 新建几何集 #{i + 1}");
                    }
                    catch (Exception ex)
                    {
                        log("    [切削区域] 新建几何集失败: " + ex.Message);
                        set = null;
                    }
                }

                if (set == null) continue;

                log($"    [切削区域] 集{i + 1}: 建 FaceDumbRule（{faces.Count} 面）");
                var opt = work.ScRuleFactory.CreateRuleOptions();
                opt.SetSelectedFromInactive(false);
                var rule = work.ScRuleFactory.CreateRuleFaceDumb(faces.ToArray(), opt);
                opt.Dispose();
                log($"    [切削区域] 集{i + 1}: ReplaceRules");

                object? col = GetProp(set, "ScCollector");
                col?.GetType()
                   .GetMethod("ReplaceRules", new[] { typeof(SelectionIntentRule[]), typeof(bool) })
                   ?.Invoke(col, new object[] { new SelectionIntentRule[] { rule }, false });

                setsDone++;
                facesDone += faces.Count;
                log($"    切削区域 集{setsDone}: {faces.Count} 个面");
            }

            NXObject? committed = builder.GetType()
                                         .GetMethod("Commit", Type.EmptyTypes)
                                         ?.Invoke(builder, null) as NXObject;
            builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);
            if (committed is NXOpen.CAM.Operation opAfter2) op = opAfter2;

            log($"  已设置切削区域: {setsDone} 个集 / {facesDone} 个面");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置切削区域失败: " + ex.Message);
        }
    }

    /// <summary>
    /// 确保 WORKPIECE 下有一个 MILL_AREA 几何组，并把选中的面按「集」设成它的切削区域。
    ///
    /// NX 的真实结构（journal：Record切割面积创建创建.cs）：
    ///   WORKPIECE
    ///     └── MILL_AREA（几何组）
    ///           切削区域 = 集1(面...)、集2(面...)、…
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
                log("  [警告] 切削区域没有 GeometryList");
                return area;
            }

            Part work = Sess.Parts.Work;
            var om = Sess.GetObjectManager();

            int setsDone = 0, facesDone = 0;

            for (int i = 0; i < faceSets.Count; i++)
            {
                log($"    [切削区域] 集{i + 1}: 开始解析 {faceSets[i].Length} 个面");
                var faces = new List<NXOpen.Face>();
                foreach (Tag t in faceSets[i])
                {
                    try
                    {
                        if (om.GetTaggedObject(t) is NXOpen.Face f) faces.Add(f);
                    }
                    catch { }
                }

                log($"    [切削区域] 集{i + 1}: 解析到 {faces.Count} 个面");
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

                log($"    [切削区域] 集{i + 1}: 建 FaceDumbRule（{faces.Count} 面）");
                var opt = work.ScRuleFactory.CreateRuleOptions();
                opt.SetSelectedFromInactive(false);
                var rule = work.ScRuleFactory.CreateRuleFaceDumb(faces.ToArray(), opt);
                opt.Dispose();
                log($"    [切削区域] 集{i + 1}: ReplaceRules");

                object? col = GetProp(set, "ScCollector");
                col?.GetType()
                   .GetMethod("ReplaceRules", new[] { typeof(SelectionIntentRule[]), typeof(bool) })
                   ?.Invoke(col, new object[] { new SelectionIntentRule[] { rule }, false });

                setsDone++;
                facesDone += faces.Count;
                log($"    切削区域 集{setsDone}: {faces.Count} 个面");
            }

            NXObject? committed = builder.GetType()
                                         .GetMethod("Commit", Type.EmptyTypes)
                                         ?.Invoke(builder, null) as NXObject;
            builder.GetType().GetMethod("Destroy", Type.EmptyTypes)?.Invoke(builder, null);

            if (committed is NCGroup ng) area = ng;

            log($"  已设置切削区域: {setsDone} 个集 / {facesDone} 个面（几何组 {AreaName}）");
        }
        catch (Exception ex)
        {
            log("  [警告] 设置切削区域失败: " + ex.Message);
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
            // 没有专用 builder 的工序（如 MILL_USER 全功能加工）：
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
        // 平面铣 CutLevelPlanar 和 3D 基类 CutLevel 是两套枚举/字段，必须分开写：
        //   平面铣：CutLevelPlanar.Types + CommonDepth / MinimumDepth / DistanceFromTop / DistanceFromFloor
        //   3D    ：CutLevel.Types + GlobalDepthPerCut（StepoverBuilder）
        object? cutLevel = GetProp(builder, "CutLevel");
        if (cutLevel != null)
        {
            if (cutLevel is NXOpen.CAM.CutLevelPlanar planarLevel)
            {
                string depthEnum = MapPlanarCutDepthType(st.CutDepthType);
                bool typeOk = SetEnumProp(planarLevel, "CutLevelType",
                    typeof(NXOpen.CAM.CutLevelPlanar.Types), depthEnum);
                bool valueOk = true;
                string detail;
                if (st.CutDepthType == "用户定义")
                {
                    bool commonOk = SetInheritableDouble(planarLevel, "CommonDepth", (double)st.DepthPerCut);
                    bool minOk = SetInheritableDouble(planarLevel, "MinimumDepth", (double)st.MinDepth);
                    bool topOk = SetInheritableDouble(planarLevel, "DistanceFromTop", (double)st.TopDistance);
                    bool floorOk = SetInheritableDouble(planarLevel, "DistanceFromFloor", (double)st.FloorDistance);
                    valueOk = commonOk && minOk && topOk && floorOk;
                    detail = $"，公共={st.DepthPerCut} 最小={st.MinDepth} 离顶={st.TopDistance} 离底={st.FloorDistance}";
                }
                else if (st.CutDepthType == "恒定")
                {
                    valueOk = SetInheritableDouble(planarLevel, "CommonDepth", (double)st.DepthPerCut);
                    detail = $"，公共={st.DepthPerCut}";
                }
                else
                {
                    detail = "（仅底面，不需要每刀深度）";
                }
                log($"  切削深度: {st.CutDepthType} ({depthEnum}){detail}" +
                    (typeOk && valueOk ? "" : "  [警告] 部分未写入"));
            }
            else
            {
                string depthEnum = MapCutDepthType(st.CutDepthType);
                bool typeOk = SetEnumProp(cutLevel, "CutLevelType",
                    typeof(NXOpen.CAM.CutLevel.Types), depthEnum);
                object? globalDepth = GetProp(cutLevel, "GlobalDepthPerCut");   // StepoverBuilder
                bool valueOk = true;
                if (globalDepth != null && st.CutDepthType == "恒定")
                {
                    SetEnumProp(globalDepth, "StepoverType",
                        typeof(NXOpen.CAM.StepoverBuilder.StepoverTypes), "Constant");
                    valueOk = SetInheritableDouble(globalDepth, "DistanceBuilder", (double)st.DepthPerCut);
                }
                log($"  切削深度: {st.CutDepthType} ({depthEnum})" +
                    (st.CutDepthType == "恒定" ? $" = {st.DepthPerCut}" : "（自动/仅底面，不指定每刀深度）") +
                    (typeOk && valueOk ? "" : "  [警告] 部分未写入"));
            }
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

        // 径向分层 / 附加刀路（平面铣，轮廓模式）：
        //   NX 2606 实测（Test\Radial_test\radialtest_result.txt）：
        //     PlanarMillingBuilder.AdditionalPasses = N  → 轮廓链从 1 条变 N+1 条，径向间距 = 步距(BndStepover)；
        //     MultiplePasses（侧向道次）和 BndStepover.AdditionalPasses 对轮廓无效（实测无变化）。
        //   必须在步距之后写（避免步距写入把该字段重置），且在父 builder Commit 之前。
        if (st.CutPattern == "轮廓" && st.RadialPassCount > 0)
        {
            if (builder is NXOpen.CAM.PlanarMillingBuilder pmb)
            {
                bool ok = SetIntProp(pmb, "AdditionalPasses", st.RadialPassCount);
                log(ok
                    ? $"  附加刀路（径向分层）: {st.RadialPassCount} 道（径向间距 = 步距 {st.Stepover} {st.StepoverType}）"
                    : "  [警告] 附加刀路（径向分层）未写入");
            }
            else
            {
                log("  [警告] 当前工序不是平面铣，忽略附加刀路（径向分层）设置");
            }
        }

        // 平面铣 / 型腔铣 / 等高轮廓铣：同一套 ToolpathSettings 非切削参数写入原生 builder。
        // 必须在父 builder Commit() 之前；全功能加工走上面的早退分支，不受影响。
        if (NativeNonCutting.AppliesTo(builder))
            NativeNonCutting.Apply(builder, st, log);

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

    /// <summary>写 int 属性（写不进去就返回 false，不抛异常）。</summary>
    private static bool SetIntProp(object obj, string propName, int value)
    {
        try
        {
            PropertyInfo? p = obj.GetType().GetProperty(propName);
            if (p == null || !p.CanWrite) return false;
            if (p.PropertyType != typeof(int)) return false;
            p.SetValue(obj, value);
            return true;
        }
        catch { return false; }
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

    /// <summary>平面铣 CutLevelPlanar.Types 与 3D 基类枚举不同：仅底面=FloorOnly，用户定义=UserDefined。</summary>
    private static string MapPlanarCutDepthType(string cn) => cn switch
    {
        "恒定" => "Constant",
        "仅底面" => "FloorOnly",
        "用户定义" => "UserDefined",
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
