using System.ComponentModel;

namespace TRT;

/// <summary>
/// 刀具定义（刀具库里的一条记录）。
///
/// 分两组：
///   · 几何：Name / Type / Diameter / Corner / FluteLength / EffectiveLength
///   · 工艺：转速 / 进给 / 下刀 / 快移 / 线速度 / 每齿进给 / 每刀深度 / 材料
///
/// 工艺参数用 double? —— null 表示「未设置」，和 0 区分开。
/// </summary>
public class ToolDef : INotifyPropertyChanged
{
    // ---- 数据库主键 ----
    private int _id;

    /// <summary>
    /// 数据库主键。0 = 还没入库的新记录。
    /// 增量保存靠它区分「UPDATE 已有」还是「INSERT 新增」。
    /// </summary>
    public int Id
    {
        get => _id;
        set { _id = value; OnChanged(nameof(Id)); }
    }

    // ---- 几何 ----
    private string _name = "";
    private string _type = "平底";
    private double _diameter = 6.0;
    private double _corner = 0.0;
    private double _fluteLength = 20.0;
    private double _effectiveLength = 40.0;
    private double? _neckDia;
    private string _note = "";

    // ---- 工艺 ----
    private string _toolNo = "";
    private string _offsetNo = "";
    private string _material = "";
    private double? _speed;
    private double? _feed;
    private double? _plunge;
    private double? _rapid;
    private double? _surfaceSpeed;
    private double? _feedPerTooth;
    private double? _depthPerCut;
    private double? _pitch;

    // ---- 刀槽 / 夹持 ----
    private int? _pocketNo;
    private string _pocketName = "";
    private string _holderName = "";

    // ================= 几何 =================

    /// <summary>刀具名称，如 D63R0.8</summary>
    public string Name
    {
        get => _name;
        set { _name = value ?? ""; OnChanged(nameof(Name)); }
    }

    /// <summary>类型：平底 / 球头 / 圆鼻 / 钻头 / 丝锥</summary>
    public string Type
    {
        get => _type;
        set { _type = value ?? ""; OnChanged(nameof(Type)); }
    }

    /// <summary>直径 mm</summary>
    public double Diameter
    {
        get => _diameter;
        set { _diameter = value; OnChanged(nameof(Diameter)); }
    }

    /// <summary>圆角半径 mm</summary>
    public double Corner
    {
        get => _corner;
        set { _corner = value; OnChanged(nameof(Corner)); }
    }

    /// <summary>刃长 mm</summary>
    public double FluteLength
    {
        get => _fluteLength;
        set { _fluteLength = value; OnChanged(nameof(FluteLength)); }
    }

    /// <summary>颈部直径 mm（T 型刀专用，NX 对话框里的 ND）</summary>
    public double? NeckDia
    {
        get => _neckDia;
        set { _neckDia = value; OnChanged(nameof(NeckDia)); }
    }

    private double? _flutes = 2;

    /// <summary>刃数（用于算进给：vf = n × fz × z）</summary>
    public double? Flutes
    {
        get => _flutes;
        set { _flutes = value; OnChanged(nameof(Flutes)); }
    }

    /// <summary>有效长度 mm</summary>
    public double EffectiveLength
    {
        get => _effectiveLength;
        set { _effectiveLength = value; OnChanged(nameof(EffectiveLength)); }
    }

    /// <summary>备注</summary>
    public string Note
    {
        get => _note;
        set { _note = value ?? ""; OnChanged(nameof(Note)); }
    }

    // ================= 工艺 =================

    /// <summary>刀号（机床 T 号）</summary>
    public string ToolNo
    {
        get => _toolNo;
        set { _toolNo = value ?? ""; OnChanged(nameof(ToolNo)); }
    }

    /// <summary>补正号（机床 D/H 号）</summary>
    public string OffsetNo
    {
        get => _offsetNo;
        set { _offsetNo = value ?? ""; OnChanged(nameof(OffsetNo)); }
    }

    /// <summary>适用材料：钢 / 铜 / 石墨 / 铝 …</summary>
    public string Material
    {
        get => _material;
        set { _material = value ?? ""; OnChanged(nameof(Material)); }
    }

    /// <summary>主轴转速 rpm</summary>
    public double? Speed
    {
        get => _speed;
        set { _speed = value; OnChanged(nameof(Speed)); }
    }

    /// <summary>切削进给 mm/min</summary>
    public double? Feed
    {
        get => _feed;
        set { _feed = value; OnChanged(nameof(Feed)); }
    }

    /// <summary>下刀进给 mm/min</summary>
    public double? Plunge
    {
        get => _plunge;
        set { _plunge = value; OnChanged(nameof(Plunge)); }
    }

    /// <summary>快移速度 mm/min</summary>
    public double? Rapid
    {
        get => _rapid;
        set { _rapid = value; OnChanged(nameof(Rapid)); }
    }

    /// <summary>线速度 m/min</summary>
    public double? SurfaceSpeed
    {
        get => _surfaceSpeed;
        set { _surfaceSpeed = value; OnChanged(nameof(SurfaceSpeed)); }
    }

    /// <summary>每齿进给 mm/z</summary>
    public double? FeedPerTooth
    {
        get => _feedPerTooth;
        set { _feedPerTooth = value; OnChanged(nameof(FeedPerTooth)); }
    }

    /// <summary>每刀深度 mm</summary>
    public double? DepthPerCut
    {
        get => _depthPerCut;
        set { _depthPerCut = value; OnChanged(nameof(DepthPerCut)); }
    }

    /// <summary>螺距 mm（丝锥专用，如 M6×1.0 的 1.0）</summary>
    public double? Pitch
    {
        get => _pitch;
        set { _pitch = value; OnChanged(nameof(Pitch)); }
    }

    /// <summary>
    /// 默认刀槽编号（NX 机床视图里的「刀槽」，即刀位/通道）。
    /// 注意：刀槽 ≠ 刀柄，刀槽是机床刀位上的一组刀具容器。
    /// </summary>
    public int? PocketNo
    {
        get => _pocketNo;
        set { _pocketNo = value; OnChanged(nameof(PocketNo)); }
    }

    /// <summary>刀槽名称（NX 机床视图里的通道名，如「开粗刀槽」）</summary>
    public string PocketName
    {
        get => _pocketName;
        set { _pocketName = value ?? ""; OnChanged(nameof(PocketName)); }
    }

    /// <summary>夹持系统名称（刀柄/夹头，如 BT40-ER32）</summary>
    public string HolderName
    {
        get => _holderName;
        set { _holderName = value ?? ""; OnChanged(nameof(HolderName)); }
    }

    // ================= 通用 =================

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public ToolDef Clone() => new ToolDef
    {
        Id = Id,
        Name = Name,
        Type = Type,
        Diameter = Diameter,
        Corner = Corner,
        FluteLength = FluteLength,
        EffectiveLength = EffectiveLength,
        NeckDia = NeckDia,
        Note = Note,
        ToolNo = ToolNo,
        OffsetNo = OffsetNo,
        Material = Material,
        Speed = Speed,
        Feed = Feed,
        Plunge = Plunge,
        Rapid = Rapid,
        SurfaceSpeed = SurfaceSpeed,
        FeedPerTooth = FeedPerTooth,
        DepthPerCut = DepthPerCut,
        Pitch = Pitch,
        PocketNo = PocketNo,
        PocketName = PocketName,
        HolderName = HolderName
    };

    /// <summary>工艺参数是否至少填了一项</summary>
    public bool HasProcessData =>
        Speed.HasValue || Feed.HasValue || Plunge.HasValue || Rapid.HasValue ||
        SurfaceSpeed.HasValue || FeedPerTooth.HasValue || DepthPerCut.HasValue;

    public override string ToString() => Name;
}
