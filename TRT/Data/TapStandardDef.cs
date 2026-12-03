using System.ComponentModel;

namespace TRT;

/// <summary>
/// 丝锥标准规格（一条 = 一个标准规格，如 M6×1.0 粗牙）。
///
/// 用途：建丝锥刀时按「公称直径」查出标准螺距，
/// 不用在每把刀上手工填螺距。
/// </summary>
public class TapStandardDef : INotifyPropertyChanged
{
    private string _name = "";
    private double _nominalDia = 6;
    private double _pitch = 1.0;
    private double? _pilotDia;
    private string _standard = "公制";
    private string _category = "粗牙";
    private string _note = "";

    /// <summary>规格名，如 M6 或 M8×1.0（全表唯一）</summary>
    public string Name
    {
        get => _name;
        set { _name = value ?? ""; OnChanged(nameof(Name)); }
    }

    /// <summary>标准体系：公制 / 英制 / 德标（第一级筛选）</summary>
    public string Standard
    {
        get => _standard;
        set { _standard = value ?? ""; OnChanged(nameof(Standard)); }
    }

    /// <summary>公称直径 mm</summary>
    public double NominalDia
    {
        get => _nominalDia;
        set { _nominalDia = value; OnChanged(nameof(NominalDia)); }
    }

    /// <summary>螺距 mm</summary>
    public double Pitch
    {
        get => _pitch;
        set { _pitch = value; OnChanged(nameof(Pitch)); }
    }

    /// <summary>底孔直径 mm（攻丝前钻孔用）</summary>
    public double? PilotDia
    {
        get => _pilotDia;
        set { _pilotDia = value; OnChanged(nameof(PilotDia)); }
    }

    /// <summary>牙型类别：粗牙 / 细牙 / 管螺纹（第二级筛选）</summary>
    public string Category
    {
        get => _category;
        set { _category = value ?? ""; OnChanged(nameof(Category)); }
    }

    /// <summary>备注</summary>
    public string Note
    {
        get => _note;
        set { _note = value ?? ""; OnChanged(nameof(Note)); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public override string ToString() => $"{Name} × {Pitch}（{Standard}{Category}）";
}
