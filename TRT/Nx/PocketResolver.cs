using NXOpen;
using NXOpen.CAM;

namespace TRT;

/// <summary>
/// 刀槽解析：确保 NX 机床视图里存在指定编号/名称的刀槽（刀位/通道）。
///
/// ★ 关键 API 来自 NX 自己录制的 journal（Document\Record\Record刀槽.cs）：
///
///     // 1. 找机床组
///     NCGroup machine = (NCGroup)CAMSetup.CAMGroupCollection.FindObject("GENERIC_MACHINE");
///
///     // 2. 建刀槽 —— 名字虽然叫 CreateToolWithUserName，实际是建机床组
///     NCGroup pocket = CAMSetup.CAMGroupCollection.CreateToolWithUserName(
///         machine,                    // 父组
///         "mill_contour",             // typeName
///         "MCT_POCKET",               // subtypeName ← 刀槽专用
///         NCGroupCollection.UseDefaultName.False,
///         "1",                        // 名称
///         "1");                       // 用户名
///
///     // 3. 属性用 MachinePocketGroupBuilder 设置
///     var b = CAMSetup.CAMGroupCollection.CreateMachinePocketGroupBuilder(pocket);
///     b.NumberOfTools = 10;   // 容量
///     b.Commit();
///     b.Destroy();
///
/// 注意：刀槽 ≠ 刀柄。刀槽是机床刀位（一个容器，可装多把刀）；
///       「夹持系统」(HoldingSystemsList) 才是刀柄/夹头。
/// </summary>
internal static class PocketResolver
{
    /// <summary>机床组名称（NX 默认）</summary>
    public const string MachineGroupName = "GENERIC_MACHINE";

    /// <summary>
    /// 确保刀槽存在：先按名称复用，没有就在机床组下新建。
    /// capacity 为刀槽容量（一个刀槽能装几把刀），复用已有刀槽时也会更新。
    /// 返回刀槽组；失败返回 null。
    /// </summary>
    public static NCGroup? Ensure(CAMSetup setup, int pocketNo, string pocketName,
                                  int capacity, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(pocketName))
            pocketName = pocketNo.ToString();

        if (capacity < 1) capacity = 1;

        // ---- 1. 先找已存在的 ----
        NCGroup? pocket = TryFind(setup, pocketName);

        if (pocket != null)
        {
            log($"  复用刀槽「{pocketName}」");
            return ApplySettings(setup, pocket, pocketNo, capacity, log) ?? pocket;
        }

        // ---- 2. 找不到机床组就没法建 ----
        NCGroup? machine = TryFind(setup, MachineGroupName);
        if (machine == null)
        {
            log($"  [警告] 找不到机床组 {MachineGroupName}，刀槽未创建");
            return null;
        }

        // ---- 3. 新建刀槽 ----
        try
        {
            pocket = setup.CAMGroupCollection.CreateToolWithUserName(
                machine,
                "mill_contour",
                "MCT_POCKET",
                NCGroupCollection.UseDefaultName.False,
                pocketName,
                pocketNo.ToString());

            log($"  已创建刀槽「{pocketName}」(编号 {pocketNo})");
        }
        catch (Exception ex)
        {
            log("  [失败] 创建刀槽: " + ex.Message);
            return null;
        }

        // ---- 4. 设置属性 ----
        return ApplySettings(setup, pocket, pocketNo, capacity, log) ?? pocket;
    }

    /// <summary>
    /// 设置刀槽属性：刀槽编号 + 刀槽ID字符串 + 容量。
    ///
    /// ★ 两个坑：
    ///   1. CreateToolWithUserName 只给了「名称」和「用户名」，
    ///      刀槽编号(PocketId) 是独立字段，必须单独设。
    ///   2. **Commit() 会返回一个可能被替换的新对象**，必须用返回值！
    ///      用旧 handle 继续操作（比如当建刀的父组）会留下坏对象，
    ///      关闭部件时 NX 直接崩溃（内部错误：内存访问违例）。
    /// </summary>
    private static NCGroup? ApplySettings(CAMSetup setup, NCGroup pocket,
                                          int pocketNo, int capacity, Action<string> log)
    {
        try
        {
            MachinePocketGroupBuilder? b =
                setup.CAMGroupCollection.CreateMachinePocketGroupBuilder(pocket);

            if (b == null) return null;

            // 刀槽编号
            try { b.PocketIdBuilder.Value = pocketNo; } catch { }

            // 刀槽 ID 字符串（对话框里「刀槽 ID」那一栏，按编号模式就是编号的文本）
            try { b.PocketIdStringBuilder.Value = pocketNo.ToString(); } catch { }

            // 调整号 / 切补号 —— 和刀槽编号一致（journal 里就是 18/18/18）
            try { b.AdjustIdBuilder.Value = pocketNo; } catch { }
            try { b.CutcomIdBuilder.Value = pocketNo; } catch { }

            // 容量
            b.NumberOfTools = capacity;

            NXObject? committed = b.Commit();
            b.Destroy();

            log($"    刀槽编号 = {pocketNo}，容量 = {capacity}");

            // ★ 用 Commit 返回的对象，不要用旧的 handle
            return committed as NCGroup;
        }
        catch (Exception ex)
        {
            log("  [警告] 设置刀槽属性失败: " + ex.Message);
            return null;
        }
    }

    /// <summary>取机床组（GENERIC_MACHINE）；找不到返回 null</summary>
    public static NCGroup? FindMachine(CAMSetup setup) => TryFind(setup, MachineGroupName);

    /// <summary>按名称查组，找不到返回 null（FindObject 未找到时会抛异常，这里吞掉）</summary>
    private static NCGroup? TryFind(CAMSetup setup, string name)
    {
        try
        {
            TaggedObject? o = setup.CAMGroupCollection.FindObject(name);
            return o as NCGroup;
        }
        catch
        {
            return null;
        }
    }
}
