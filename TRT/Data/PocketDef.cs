using System.ComponentModel;

namespace TRT;

/// <summary>
/// 刀槽定义（机床刀位/通道）。
///
/// 注意概念区分：
///   · 刀槽(Pocket)  = NX 机床视图里的「刀位/通道」，一个容器，能装多把刀
///   · 夹持系统(Holder) = 刀柄/夹头，装在刀槽里
///
/// 容量(Capacity)属于刀槽，不属于刀具 —— 所以单独建表管理。
/// </summary>
public class PocketDef : INotifyPropertyChanged
{
    private int _pocketNo = 1;
    private string _name = "";
    private int _capacity = 10;
    private string _note = "";

    /// <summary>刀槽编号（NX 里的刀槽 ID）</summary>
    public int PocketNo
    {
        get => _pocketNo;
        set { _pocketNo = value; OnChanged(nameof(PocketNo)); }
    }

    /// <summary>刀槽名称，如「开粗刀槽」「精铣刀槽」</summary>
    public string Name
    {
        get => _name;
        set { _name = value ?? ""; OnChanged(nameof(Name)); }
    }

    /// <summary>容量：这个刀槽能装几把刀</summary>
    public int Capacity
    {
        get => _capacity;
        set { _capacity = value < 1 ? 1 : value; OnChanged(nameof(Capacity)); }
    }

    /// <summary>备注</summary>
    public string Note
    {
        get => _note;
        set { _note = value ?? ""; OnChanged(nameof(Note)); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public PocketDef Clone() => new PocketDef
    {
        PocketNo = PocketNo,
        Name = Name,
        Capacity = Capacity,
        Note = Note
    };

    public override string ToString() => $"{PocketNo} - {Name}";
}
