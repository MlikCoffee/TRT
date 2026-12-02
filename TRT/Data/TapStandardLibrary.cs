namespace TRT;

/// <summary>
/// 丝锥标准规格的默认数据。
///
/// 只在「首次创建 TapStandards 表」时灌入，之后由用户在界面里维护，
/// 程序不会覆盖（避免用户改过的数据被重置）。
///
/// 目前只灌公制粗牙 + 公制细牙（GB/T 193 / GB/T 196）。
/// 英制（UNC/UNF）和德标留空，等用户提供正式资料后再补。
///
/// 两级分类：
///   标准体系 Standard = 公制 / 英制 / 德标
///   牙型     Category = 粗牙 / 细牙 / 管螺纹
/// </summary>
internal static class TapStandardLibrary
{
    /// <summary>标准体系候选（界面下拉用）</summary>
    public static readonly string[] Systems = { "公制", "英制", "德标" };

    /// <summary>牙型候选（界面下拉用）</summary>
    public static readonly string[] Categories = { "粗牙", "细牙", "管螺纹" };

    public static List<TapStandardDef> Defaults()
    {
        var list = new List<TapStandardDef>();

        // ---------- 公制粗牙 ----------
        var coarse = new (string name, double dia, double pitch)[]
        {
            ("M1.6", 1.6, 0.35), ("M2", 2.0, 0.40),  ("M2.5", 2.5, 0.45),
            ("M3",   3.0, 0.50), ("M4", 4.0, 0.70),  ("M5",   5.0, 0.80),
            ("M6",   6.0, 1.00), ("M8", 8.0, 1.25),  ("M10", 10.0, 1.50),
            ("M12", 12.0, 1.75), ("M14", 14.0, 2.00), ("M16", 16.0, 2.00),
            ("M18", 18.0, 2.50), ("M20", 20.0, 2.50), ("M22", 22.0, 2.50),
            ("M24", 24.0, 3.00), ("M27", 27.0, 3.00), ("M30", 30.0, 3.50),
            ("M33", 33.0, 3.50), ("M36", 36.0, 4.00),
        };

        foreach (var (name, dia, pitch) in coarse)
        {
            list.Add(new TapStandardDef
            {
                Name = name, Standard = "公制", Category = "粗牙",
                NominalDia = dia, Pitch = pitch
            });
        }

        // ---------- 公制细牙 ----------
        // 名称带螺距，避免和粗牙重名（全表 Name 唯一）
        var fine = new (string name, double dia, double pitch)[]
        {
            ("M3×0.35",   3.0, 0.35), ("M4×0.5",   4.0, 0.50),
            ("M5×0.5",    5.0, 0.50), ("M6×0.75",  6.0, 0.75),
            ("M8×1.0",    8.0, 1.00), ("M8×0.75",  8.0, 0.75),
            ("M10×1.25", 10.0, 1.25), ("M10×1.0", 10.0, 1.00),
            ("M12×1.5",  12.0, 1.50), ("M12×1.25", 12.0, 1.25),
            ("M14×1.5",  14.0, 1.50),
            ("M16×1.5",  16.0, 1.50),
            ("M18×1.5",  18.0, 1.50), ("M18×2.0", 18.0, 2.00),
            ("M20×1.5",  20.0, 1.50), ("M20×2.0", 20.0, 2.00),
            ("M22×1.5",  22.0, 1.50),
            ("M24×2.0",  24.0, 2.00),
            ("M27×2.0",  27.0, 2.00),
            ("M30×2.0",  30.0, 2.00),
        };

        foreach (var (name, dia, pitch) in fine)
        {
            list.Add(new TapStandardDef
            {
                Name = name, Standard = "公制", Category = "细牙",
                NominalDia = dia, Pitch = pitch
            });
        }

        return list;
    }
}
