using System.ComponentModel;

namespace TRT;

/// <summary>
/// 丝锥切削参数（材料 + 丝锥类型 + 规格段 → 转速/进给范围）。
///
/// 数据来源：Document\Tool\ToolDocumentation\丝锥转速进给常用对照表.docx
/// 用途：建丝锥工序时按「材料 + 直径」自动带出推荐转速和进给。
///
/// 单位：转速 r/min，进给 mm/r（注意是每转进给，不是 mm/min）。
/// </summary>
public class TapParamDef : INotifyPropertyChanged
{
    private string _material = "";
    private string _hardness = "";
    private string _toolType = "高速钢（HSS）";
    private string _sizeRange = "M3-M6";
    private int _rpmLow = 600;
    private int _rpmHigh = 900;
    private double _feedLow = 0.2;
    private double _feedHigh = 0.35;
    private string _note = "";

    /// <summary>材料，如「中碳钢（45#）」</summary>
    public string Material
    {
        get => _material;
        set { _material = value ?? ""; OnChanged(nameof(Material)); }
    }

    /// <summary>材料硬度范围，如「18-25」(HRC)</summary>
    public string Hardness
    {
        get => _hardness;
        set { _hardness = value ?? ""; OnChanged(nameof(Hardness)); }
    }

    /// <summary>丝锥类型：高速钢（HSS）/ 硬质合金</summary>
    public string ToolType
    {
        get => _toolType;
        set { _toolType = value ?? ""; OnChanged(nameof(ToolType)); }
    }

    /// <summary>规格段，如「M3-M6」「M8-M12」</summary>
    public string SizeRange
    {
        get => _sizeRange;
        set { _sizeRange = value ?? ""; OnChanged(nameof(SizeRange)); }
    }

    /// <summary>推荐转速下限 r/min</summary>
    public int RpmLow
    {
        get => _rpmLow;
        set { _rpmLow = value; OnChanged(nameof(RpmLow)); }
    }

    /// <summary>推荐转速上限 r/min</summary>
    public int RpmHigh
    {
        get => _rpmHigh;
        set { _rpmHigh = value; OnChanged(nameof(RpmHigh)); }
    }

    /// <summary>推荐进给下限 mm/r</summary>
    public double FeedLow
    {
        get => _feedLow;
        set { _feedLow = value; OnChanged(nameof(FeedLow)); }
    }

    /// <summary>推荐进给上限 mm/r</summary>
    public double FeedHigh
    {
        get => _feedHigh;
        set { _feedHigh = value; OnChanged(nameof(FeedHigh)); }
    }

    /// <summary>备注</summary>
    public string Note
    {
        get => _note;
        set { _note = value ?? ""; OnChanged(nameof(Note)); }
    }

    /// <summary>转速取中值（界面上只有一个转速框时用）</summary>
    public int RpmMid => (RpmLow + RpmHigh) / 2;

    /// <summary>进给取中值</summary>
    public double FeedMid => (FeedLow + FeedHigh) / 2.0;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public override string ToString() =>
        $"{Material} / {ToolType} / {SizeRange} → {RpmLow}-{RpmHigh} r/min, {FeedLow}-{FeedHigh} mm/r";
}
