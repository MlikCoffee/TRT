using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 工序创建窗口 —— 仿 NX 工序对话框的结构：左侧分类 + 右侧内容 + 底部确认。
///
/// 和原来的内嵌参数面板相比：
///   · 几何体单独一页，支持「部件」和「切削区域」分别选择
///   · 分类切换不会把整页滚走
///   · 可以独立拖动、和主窗口并排
///
/// 只负责收集参数；真正的 NX 调用由 MainForm 处理（它持有 session 和忙状态）。
/// </summary>
public sealed class OperationWindow : Form
{
    private readonly ListBox _nav;
    private readonly Panel _host;
    private readonly Dictionary<string, Panel> _pages = new();
    private readonly Label _hint;
    /// <summary>编辑模式：只显示「非切削移动」页，用于改已有原生工序的非切削参数</summary>
    private readonly bool _editOnly;

    private TextBox _txtName = null!;
    private ComboBox _cmbType = null!, _cmbTool = null!, _cmbPattern = null!, _cmbStepType = null!;
    private Label _lblStep = null!;
    // 非切削移动（v3，NX 风格进退刀；全功能加工走 UDOP，原生模板写 NonCuttingBuilder）
    private ComboBox _cmbClosedEntry = null!, _cmbOpenEntry = null!;
    private TextBox _txtEngageHelixDiameter = null!, _txtEngageRampAngle = null!, _txtEngageHeight = null!;
    private ComboBox _cmbEngageHelixDiameterUnit = null!, _cmbEngageHeightFrom = null!;
    private TextBox _txtEngageArcRadius = null!, _txtEngageArcAngle = null!, _txtEngageLeadLength = null!;
    private ComboBox _cmbEngageArcRadiusUnit = null!, _cmbEngageLeadLengthUnit = null!;
    private ComboBox _cmbRetractType = null!, _cmbRetractFinalType = null!;
    private TextBox _txtRetractLength = null!, _txtRetractArcRadius = null!, _txtRetractArcAngle = null!;
    private ComboBox _cmbRetractLengthUnit = null!, _cmbRetractArcRadiusUnit = null!;
    // 安全高度 / 进给（沿用 v1.5 字段；纯 TextBox）
    private TextBox _txtSafeClearance = null!, _txtPlungeFeed = null!, _txtLeadFeed = null!;
    private ComboBox _cmbDepthType = null!;
    private ComboBox _cmbProcessType = null!;
    private TextBox _txtStep = null!, _txtDepth = null!;
    private TextBox _txtMinDepth = null!, _txtTopDist = null!, _txtFloorDist = null!;
    private Label _lblDepthType = null!, _lblDepth = null!, _lblMinDepth = null!, _lblTopDist = null!, _lblFloorDist = null!, _lblCutTip = null!;

    // 全功能加工（B 新工序）自己的深度/切削层字段
    private Panel _cutNxGroup = null!, _cutUserPanel = null!;
    private ComboBox _cmbZMode = null!;
    private TextBox _txtZValues = null!;
    private Button _btnPickZ = null!;
    private TextBox _txtZ0 = null!, _txtZTerm = null!, _txtZStep = null!, _txtZCount = null!;
    private Label _lblZMode = null!, _lblZValues = null!, _lblZ0 = null!, _lblZTerm = null!, _lblZStep = null!, _lblZCount = null!, _lblZTip = null!, _lblZPick = null!;

    // 数值输入统一用纯 TextBox（不用 NumericUpDown 的上下箭头/滚动微调；用户 2026-12-27 要求，默认 TextBox）
    private TextBox _txtVc = null!, _txtFz = null!, _txtZ = null!;
    private TextBox _txtRpm = null!, _txtFeed = null!;
    private ComboBox _cmbDc = null!;

    /// <summary>当前刀具直径（优先用刀具库里存的，取不到再从刀名解析）</summary>
    private double _dc;

    /// <summary>刀名 → 刀具库定义（取直径/线速度/每齿进给/刃数）</summary>
    private readonly Dictionary<string, ToolDef> _defs = new(StringComparer.OrdinalIgnoreCase);
    private Label _lblMcs = null!;
    private Label _lblBody = null!;
    private DataGridView _gridSets = null!;
    private Label _lblBlank = null!, _lblCheck = null!;

    // 平面铣专用：边界（曲线/边）+ 底面（面）
    private Label _lblBoundary = null!, _lblFloor = null!, _lblTop = null!;
    // 全功能加工专用：轨迹边（创建时离散写入工序属性快照，UDOP 按切削层生成轨迹）
    private Label _lblTrajectory = null!;
    private Panel? _geoPage;
    private string _mcsText = "";
    private string _blankText = "", _checkText = "";
    private bool _bodyLocked;   // 已有 WORKPIECE 部件：只读，不显示「选择」
    private string _boundaryText = "", _floorText = "", _topText = "";
    private NXOpen.Tag[] _boundaryTags = Array.Empty<NXOpen.Tag>();
    private NXOpen.Tag _floorTag;
    private NXOpen.Tag _topTag;
    private ComboBox _cmbToolSide = null!;
    // 径向分层（附加刀路）：只有「平面铣 / 全功能加工」+「轮廓」模式才有
    private Panel _radialGroup = null!;
    private TextBox _txtRadialPasses = null!, _txtRadialStep = null!;
    private ComboBox _cmbRadialDir = null!;
    private Label _lblRadialStep = null!, _lblRadialDir = null!, _lblRadialTip = null!;
    private string _trajectoryText = "";
    private NXOpen.Tag[] _trajectoryTags = Array.Empty<NXOpen.Tag>();

    private NXOpen.Tag _blankTag, _checkTag;

    /// <summary>切削面积的所有「集」，每个元素是一组面的 Tag</summary>
    private readonly List<NXOpen.Tag[]> _cutSets = new();

    private string _bodyText = "";

    /// <summary>请求在 NX 里选择部件</summary>
    public event EventHandler? BodySelectRequested;

    /// <summary>请求在 NX 里选择切削区域</summary>
    public event EventHandler? FacesSelectRequested;

    /// <summary>请求在 NX 里选择毛坯</summary>
    public event EventHandler? BlankSelectRequested;

    /// <summary>请求在 NX 里选择检查体</summary>
    public event EventHandler? CheckSelectRequested;

    /// <summary>请求在 NX 里选择边界（曲线/边）</summary>
    public event EventHandler? BoundarySelectRequested;

    /// <summary>请求在 NX 里选择轨迹边（全功能加工）</summary>
    public event EventHandler? TrajectorySelectRequested;

    /// <summary>请求在 NX 里选择底面（面）</summary>
    public event EventHandler? FloorSelectRequested;

    /// <summary>请求在 NX 里选择顶面（面；平面铣的顶部平面 = 刀路 Z 顶点，与底面分开才能分层）</summary>
    public event EventHandler? TopSelectRequested;

    /// <summary>请求在 NX「点」对话框里选模型点（取 MCS 下的 Z）</summary>
    public event EventHandler? PointsPickRequested;

    /// <summary>点了「应用」（不关窗口，只创建）</summary>
    public event EventHandler? ApplyRequested;

    /// <summary>
    /// nonCuttingEditOnly=true：编辑模式——只显示「非切削移动」一页，用于修改
    /// 已存在的原生工序（平面铣/型腔铣/等高轮廓铣）的非切削参数。
    /// </summary>
    public OperationWindow(bool nonCuttingEditOnly = false)
    {
        _editOnly = nonCuttingEditOnly;
        Text = nonCuttingEditOnly ? "编辑工序非切削参数" : "创建工序";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1000, 800);
        MinimumSize = new Size(840, 680);
        Font = new Font("Microsoft YaHei UI", 9F);
        BackColor = Theme.WindowBg;
        ShowIcon = false;

        // 左侧分类
        _nav = new ListBox
        {
            Dock = DockStyle.Left,
            Width = 200,
            BorderStyle = BorderStyle.None,
            IntegralHeight = false,
            ItemHeight = 34,
            DrawMode = DrawMode.OwnerDrawFixed,
            Font = new Font("Microsoft YaHei UI", 9.5F)
        };
        foreach (string s in new[] { "主要", "几何体", "进给率和速度", "切削层", "策略", "非切削移动", "选项" })
            _nav.Items.Add(s);
        _nav.DrawItem += OnDrawNavItem;
        _nav.SelectedIndexChanged += (_, _) => SwitchPage(_nav.SelectedItem?.ToString() ?? "主要");

        // 右侧内容
        _host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 12, 8), BackColor = Theme.WindowBg };

        // 底部按钮条：用 FlowLayoutPanel 右对齐，绝对坐标在不同窗口宽度下会把按钮挤出可视区
        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 58,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 12, 14, 12),
            BackColor = Theme.WindowBg
        };

        var btnOk = new Button { Text = "创建刀路", Size = new Size(112, 34), Tag = "primary", UseVisualStyleBackColor = true };
        var btnApply = new Button { Text = "应用", Size = new Size(84, 34), UseVisualStyleBackColor = true };
        var btnCancel = new Button { Text = "取消", Size = new Size(84, 34), UseVisualStyleBackColor = true };

        bottom.Controls.Add(btnOk);
        bottom.Controls.Add(btnApply);
        bottom.Controls.Add(btnCancel);

        _hint = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 26,
            ForeColor = Theme.TextMuted,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(14, 0, 0, 0),
            Text = "提示：几何体页读取 WORKPIECE 的部件/毛坯/检查体；全功能加工可设轨迹边 / 切削区域；3D 切削区域可选多个集"
        };

        Controls.Add(_host);
        Controls.Add(_nav);
        Controls.Add(_hint);
        Controls.Add(bottom);

        BuildPages();
        CalcInput.Hook(this);   // 所有数值文本框：回车计算简单表达式（保留 3 位小数）

        btnOk.Click += (_, _) =>
        {
            LastSettings = GetSettings();     // 先取值：Close() 之后控件就销毁了
            LastCutSets = new List<NXOpen.Tag[]>(_cutSets);
            LastBlankTag = _blankTag;
            LastCheckTag = _checkTag;
            LastBoundaryTags = _boundaryTags;
            LastFloorTag = _floorTag;
            LastTopTag = _topTag;
            LastTrajectoryTags = _trajectoryTags;
            DialogResult = DialogResult.OK;
            Close();
        };
        btnApply.Click += (_, _) =>
        {
            LastSettings = GetSettings();
            LastCutSets = new List<NXOpen.Tag[]>(_cutSets);
            LastBlankTag = _blankTag;
            LastCheckTag = _checkTag;
            LastBoundaryTags = _boundaryTags;
            LastFloorTag = _floorTag;
            LastTopTag = _topTag;
            LastTrajectoryTags = _trajectoryTags;
            ApplyRequested?.Invoke(this, EventArgs.Empty);
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        if (_editOnly)
        {
            // 编辑模式：只有「非切削移动」一页；隐藏左侧分类，主按钮变成「应用参数」
            btnOk.Text = "应用参数";
            btnApply.Visible = false;
            _nav.Visible = false;
            _hint.Text = "编辑模式：这里改的是已有原生工序（平面铣/型腔铣/等高轮廓铣）的非切削移动参数，"
                + "点「应用参数」写回 NX 并重新生成刀路。";
            SwitchPage("非切削移动");
        }

        _nav.SelectedIndex = _editOnly ? 5 : 0;   // 5 = 非切削移动
        Theme.Apply(this);

        // 防止窗口跑到屏幕外（多显示器/缩放时 CenterScreen 也不一定稳）
        Shown += (_, _) => ClampToScreen();
    }

    private void ClampToScreen()
    {
        Rectangle wa = Screen.FromControl(this).WorkingArea;

        if (Width > wa.Width) Width = wa.Width - 40;
        if (Height > wa.Height) Height = wa.Height - 40;

        int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - Width));
        int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height));
        Location = new Point(x, y);
    }

    private void OnDrawNavItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;

        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? Color.FromArgb(229, 241, 251) : Color.White))
            e.Graphics.FillRectangle(bg, e.Bounds);

        using (var fg = new SolidBrush(sel ? Theme.Accent : Theme.Text))
            e.Graphics.DrawString(_nav.Items[e.Index].ToString(), e.Font!, fg,
                e.Bounds.Left + 18, e.Bounds.Top + 8);
    }

    private void SwitchPage(string key)
    {
        if (key == "切削层") UpdateCutLevelPage();
        foreach (var kv in _pages) kv.Value.Visible = kv.Key == key;
    }

    // ==================================================================
    // 页面
    // ==================================================================
    private void BuildPages()
    {
        _pages["主要"] = BuildMainPage();
        _pages["几何体"] = BuildGeometryPage();
        _pages["进给率和速度"] = BuildFeedPage();
        _pages["切削层"] = BuildCutLevelPage();
        _pages["策略"] = BuildTipPage("策略", "陡峭/非陡峭策略、合并距离等，后续版本接入。");
        _pages["非切削移动"] = BuildNonCuttingPage();
        _pages["选项"] = BuildOptionsPage();

        foreach (var p in _pages.Values)
        {
            p.Dock = DockStyle.Fill;
            p.Visible = false;
            _host.Controls.Add(p);
        }
    }

    private Panel Group(string title, int x, int y, int w, int h, out int contentTop)
    {
        var box = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        var lb = new Label { Text = title, AutoSize = true, Location = new Point(12, 10), ForeColor = Theme.Accent, Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold) };
        box.Controls.Add(lb);
        contentTop = 38;
        return box;
    }

    private Label RowLabel(string text, int x, int y) =>
        new() { Text = text, AutoSize = true, Location = new Point(x, y + 6), ForeColor = Theme.Text };

    private Panel BuildMainPage()
    {
        var page = new Panel { BackColor = Theme.WindowBg };

        // 工序 + 刀具
        var g1 = Group("主要", 0, 0, 760, 120, out int t1);
        _txtName = new TextBox { Location = new Point(430, t1 + 4), Size = new Size(300, 28), Text = "TRT_OP" };
        _cmbType = new ComboBox { Location = new Point(430, t1 + 42), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbType.Items.AddRange(new object[] { "平面铣", "型腔铣", "等高轮廓铣", "全功能加工" });
        _cmbType.SelectedIndex = 0;
        // 工序类型变了 → 几何体页跟着变（平面铣：边界+底面；型腔/等高：切削区域）
        // 平面铣用开放边界，默认必须「轮廓」；跟随部件/跟随周边会生成空刀轨。
        _cmbType.SelectedIndexChanged += (_, _) =>
        {
            ResetTypeSpecificSelections(SelectedOperationType);
            UpdatePatternOptions();
            RebuildGeometryPage();
            UpdateCutLevelPage();
            // 换工序类型 → 径向附加刀路清零（不同类型的径向含义不同，避免残留值进生成）
            if (_txtRadialPasses != null) _txtRadialPasses.Text = "0";
            UpdateRadialPanel();
        };
        g1.Controls.Add(RowLabel("工序名称", 12, t1));
        g1.Controls.Add(RowLabel("工序类型", 12, t1 + 38));
        g1.Controls.Add(_txtName);
        g1.Controls.Add(_cmbType);

        // 刀轨设置
        var g2 = Group("刀轨设置", 0, 128, 760, 226, out int t2);
        int y = t2;
        _cmbTool = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };

        // 选刀时同步到「进给率和速度」页的直径下拉
        _cmbTool.SelectedIndexChanged += (_, _) =>
        {
            if (_cmbDc == null) return;
            string name = _cmbTool.SelectedItem?.ToString() ?? "";
            if (name.Length == 0) return;

            if (!_cmbDc.Items.Contains(name)) _cmbDc.Items.Add(name);
            if (!Equals(_cmbDc.SelectedItem, name)) _cmbDc.SelectedItem = name;
        };

        g2.Controls.Add(RowLabel("刀具", 12, y));
        g2.Controls.Add(_cmbTool);
        y += 42;

        _cmbPattern = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        g2.Controls.Add(RowLabel("切削模式", 12, y));
        g2.Controls.Add(_cmbPattern);
        y += 42;

        _cmbStepType = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbStepType.SelectedIndexChanged += (_, _) => UpdateStepLabel();
        g2.Controls.Add(RowLabel("步距模式", 12, y));
        g2.Controls.Add(_cmbStepType);
        y += 42;

        _txtStep = MakeText(430, y, 300, "10");
        _lblStep = RowLabel("步距 %", 12, y);   // 默认模式=刀具百分比（用户 2027-01-01 定），标签随模式自动切换
        g2.Controls.Add(_lblStep);
        g2.Controls.Add(_txtStep);

        // 径向分层（附加刀路）：放在「刀轨设置」组下面。
        // 平面铣：附加刀路数 = 轮廓外再切几圈，径向间距用「刀轨设置」里的步距（NX 原生语义）。
        // 全功能加工：附加刀路相对基准轨迹等距偏置，步距/方向自己定。
        var g3 = Group("径向分层（附加刀路）", 0, 366, 760, 168, out int t3);
        _radialGroup = g3;
        int ry = t3;
        _txtRadialPasses = MakeText(430, ry, 300, "0");
        g3.Controls.Add(RowLabel("附加刀路数", 12, ry));
        g3.Controls.Add(_txtRadialPasses);
        ry += 42;

        _txtRadialStep = MakeText(430, ry, 300, "10");
        _lblRadialStep = RowLabel("径向步距 mm", 12, ry);
        g3.Controls.Add(_lblRadialStep);
        g3.Controls.Add(_txtRadialStep);
        ry += 42;

        _cmbRadialDir = new ComboBox { Location = new Point(430, ry + 2), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbRadialDir.Items.AddRange(new object[] { "左", "右" });
        _cmbRadialDir.SelectedIndex = 0;
        _lblRadialDir = RowLabel("径向方向", 12, ry);
        g3.Controls.Add(_lblRadialDir);
        g3.Controls.Add(_cmbRadialDir);
        ry += 42;

        _lblRadialTip = new Label { AutoSize = true, Location = new Point(12, ry), ForeColor = Theme.TextMuted };
        g3.Controls.Add(_lblRadialTip);

        // 切削模式变了 → 径向分层组跟着显隐（只有「轮廓」有径向附加刀路）
        _cmbPattern.SelectedIndexChanged += (_, _) => UpdateRadialPanel();

        UpdatePatternOptions();
        UpdateRadialPanel();
        page.Controls.Add(g1);
        page.Controls.Add(g2);
        page.Controls.Add(g3);
        return page;
    }

    /// <summary>径向分层是否适用：只有「平面铣 / 全功能加工」+「轮廓」模式。</summary>
    private bool RadialApplicable()
    {
        string opType = SelectedOperationType;
        if (opType != "平面铣" && opType != "全功能加工") return false;
        string pattern = _cmbPattern?.SelectedItem?.ToString() ?? "";
        return pattern == "轮廓";
    }

    /// <summary>
    /// 径向分层组的显隐与文案。
    ///   · 平面铣：只填「附加刀路数」；径向间距 = 刀轨设置里的步距（NX 平面铣原生语义）。
    ///   · 全功能加工：附加刀路数 + 径向步距 + 径向方向（相对基准轨迹等距偏置）。
    /// </summary>
    private void UpdateRadialPanel()
    {
        if (_radialGroup == null) return;

        bool show = RadialApplicable();
        _radialGroup.Visible = show;
        if (!show) return;

        bool isUser = SelectedOperationType == "全功能加工";
        _lblRadialStep.Visible = isUser;
        _txtRadialStep.Visible = isUser;
        _lblRadialDir.Visible = isUser;
        _cmbRadialDir.Visible = isUser;

        // 提示文字紧跟可见的最后一行；组高度按可见行数收紧（平面铣只有 1 行，别留大片空白）
        int rows = isUser ? 3 : 1;
        _lblRadialTip.Location = new Point(12, 38 + 42 * rows + 4);
        _radialGroup.Height = isUser ? 212 : 112;

        _lblRadialTip.Text = isUser
            ? "附加刀路在基准轨迹旁等距偏置（沿前进方向左/右），每道都有独立进退刀与安全高度。"
            : "附加刀路 = 轮廓外再切几圈，径向间距取「刀轨设置」里的步距。";
    }

    /// <summary>
    /// 按工序类型切换「切削模式 / 步距模式」的可选项：
    ///   · 全功能加工：切削模式 = 轮廓 / 上下往复 / 平面往复 / 螺旋 / 点位；步距模式 = 恒定 / 刀具百分比
    ///   · 平面铣 / 3D：沿用 跟随部件 / 跟随周边 / 轮廓；恒定 / 刀具百分比 / 残余高度
    /// </summary>
    private void UpdatePatternOptions()
    {
        if (_cmbPattern == null || _cmbStepType == null) return;

        string opType = SelectedOperationType;
        bool isUser = opType == "全功能加工";
        bool isPlanar = opType == "平面铣";

        _cmbPattern.Items.Clear();
        _cmbPattern.Items.AddRange(isUser
            ? new object[] { "轮廓", "上下往复", "平面往复", "螺旋", "点位" }
            : new object[] { "跟随部件", "跟随周边", "轮廓" });
        // 全功能加工 / 平面铣默认轮廓；3D 默认跟随部件
        _cmbPattern.SelectedIndex = isUser ? 0 : (isPlanar ? 2 : 0);

        _cmbStepType.Items.Clear();
        _cmbStepType.Items.AddRange(isUser
            ? new object[] { "恒定", "刀具百分比" }
            : new object[] { "恒定", "刀具百分比", "残余高度" });
        // 默认「刀具百分比」（用户 2027-01-01 定）：步距按刀具直径百分比（D12/10% = 1.2mm）
        _cmbStepType.SelectedIndex = 1;

        UpdateStepLabel();
    }

    /// <summary>步距模式=「刀具百分比」时标签改成 %；恒定 / 残余高度仍是 mm（平面铣同样适用）</summary>
    private void UpdateStepLabel()
    {
        if (_lblStep == null) return;
        bool pct = _cmbStepType.SelectedItem?.ToString() == "刀具百分比";
        _lblStep.Text = pct ? "步距 %" : "步距 mm";
    }

    private Panel BuildCutLevelPage()
    {
        var page = new Panel { BackColor = Theme.WindowBg };
        var g = Group("切削层", 0, 0, 760, 520, out int t);
        _cutNxGroup = g;
        int y = t;

        _cmbDepthType = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _lblDepthType = RowLabel("切削深度模式", 12, y);
        g.Controls.Add(_lblDepthType);
        g.Controls.Add(_cmbDepthType);
        y += 46;

        _txtDepth = MakeText(430, y, 300, "1");
        _lblDepth = RowLabel("每刀深度 mm", 12, y);
        g.Controls.Add(_lblDepth);
        g.Controls.Add(_txtDepth);
        y += 46;

        _txtMinDepth = MakeText(430, y, 300, "0");
        _lblMinDepth = RowLabel("最小深度 mm", 12, y);
        g.Controls.Add(_lblMinDepth);
        g.Controls.Add(_txtMinDepth);
        y += 46;

        _txtTopDist = MakeText(430, y, 300, "0");
        _lblTopDist = RowLabel("离顶面距离 mm", 12, y);
        g.Controls.Add(_lblTopDist);
        g.Controls.Add(_txtTopDist);
        y += 46;

        _txtFloorDist = MakeText(430, y, 300, "0");
        _lblFloorDist = RowLabel("离底面距离 mm", 12, y);
        g.Controls.Add(_lblFloorDist);
        g.Controls.Add(_txtFloorDist);
        y += 56;

        _lblCutTip = new Label
        {
            Text = "",
            AutoSize = true,
            MaximumSize = new Size(720, 0),
            Location = new Point(12, y),
            ForeColor = Theme.TextMuted
        };
        g.Controls.Add(_lblCutTip);

        page.Controls.Add(g);

        // ---- 全功能加工（B 新工序）自己的切削层 ----
        _cutUserPanel = new Panel { Location = new Point(0, 0), Size = new Size(760, 520), BackColor = Color.White, Visible = false };
        var gu = Group("切削层（全功能加工 / B 新工序）", 0, 0, 760, 520, out int tu);
        int yu = tu;

        _cmbZMode = new ComboBox { Location = new Point(430, yu), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbZMode.Items.AddRange(new object[] { "绝对", "增量" });
        _cmbZMode.SelectedIndex = 0;
        _lblZMode = RowLabel("深度模式", 12, yu);
        gu.Controls.Add(_lblZMode);
        gu.Controls.Add(_cmbZMode);
        yu += 46;

        _txtZValues = new TextBox { Location = new Point(430, yu), Size = new Size(190, 28), Text = "0" };
        _lblZValues = RowLabel("Z 列表 mm（逗号分隔）", 12, yu);
        gu.Controls.Add(_lblZValues);
        gu.Controls.Add(_txtZValues);
        _btnPickZ = new Button
        {
            Text = "选模型点",
            Location = new Point(630, yu),
            Size = new Size(100, 28),
            UseVisualStyleBackColor = true
        };
        _btnPickZ.Click += (_, _) => PointsPickRequested?.Invoke(this, EventArgs.Empty);
        gu.Controls.Add(_btnPickZ);
        yu += 46;

        _txtZ0 = MakeText(430, yu, 190, "0");
        _lblZ0 = RowLabel("起始 Z mm", 12, yu);
        gu.Controls.Add(_lblZ0);
        gu.Controls.Add(_txtZ0);
        yu += 46;

        _txtZTerm = MakeText(430, yu, 190, "");
        _lblZTerm = RowLabel("终止 Z mm", 12, yu);
        gu.Controls.Add(_lblZTerm);
        gu.Controls.Add(_txtZTerm);
        yu += 46;

        _txtZStep = MakeText(430, yu, 300, "1");
        _lblZStep = RowLabel("每层深度 mm", 12, yu);
        gu.Controls.Add(_lblZStep);
        gu.Controls.Add(_txtZStep);
        yu += 46;

        _txtZCount = MakeText(430, yu, 300, "1");
        _lblZCount = RowLabel("层数", 12, yu);
        gu.Controls.Add(_lblZCount);
        gu.Controls.Add(_txtZCount);
        yu += 56;

        _lblZTip = new Label
        {
            Text = "",
            AutoSize = true,
            MaximumSize = new Size(720, 0),
            Location = new Point(12, 130),
            ForeColor = Theme.TextMuted
        };
        gu.Controls.Add(_lblZTip);
        _lblZPick = new Label
        {
            Text = "尚未从模型选点。",
            AutoSize = true,
            MaximumSize = new Size(720, 0),
            Location = new Point(12, 330),
            ForeColor = Theme.TextMuted
        };
        gu.Controls.Add(_lblZPick);
        _cmbZMode.SelectedIndexChanged += (_, _) =>
        {
            if (_lblZPick != null) _lblZPick.Text = "尚未从模型选点。";
            UpdateUserZFields();
        };

        _cutUserPanel.Controls.Add(gu);
        page.Controls.Add(_cutUserPanel);

        UpdateCutLevelPage();
        return page;
    }

    /// <summary>全功能加工切削层：绝对=Z 列表；增量=起始 Z + 每层深度 + 层数。</summary>
    private void UpdateUserZFields()
    {
        if (_cmbZMode == null || _lblZTip == null || _lblZMode == null) return;
        bool welding = SelectedProcessType == "焊接";
        bool abs = welding || _cmbZMode.SelectedIndex <= 0;

        _lblZMode.Visible = _cmbZMode.Visible = !welding;
        _lblZValues.Text = welding ? "Z mm（焊接单层）" : "Z mm（绝对，只切一层）";
        _lblZValues.Visible = _txtZValues.Visible = welding || abs;
        _btnPickZ.Visible = true;
        _btnPickZ.Location = new Point(630, (welding || abs) ? _txtZValues.Top : _txtZ0.Top);
        _lblZ0.Visible = _txtZ0.Visible = !abs;
        _lblZTerm.Visible = _txtZTerm.Visible = !abs;
        _lblZStep.Visible = _txtZStep.Visible = !abs;
        _lblZCount.Visible = _txtZCount.Visible = !abs;

        if (welding)
        {
            _lblZTip.Location = new Point(12, 130);
            _lblZTip.Text = "B 新工序（全功能加工）切削层 · 焊接（FSW）：\r\n" +
                "  · 焊接只有一层刀路，Z 只取一个值（相对 MCS，mm）；\r\n" +
                "  · 可手输，或点「选模型点」从模型取该点 Z（再取会替换）；\r\n" +
                "  · 现有试验线会在这一个 Z 上画一遍；层间下刀暂不接。";
            _lblZPick.Location = new Point(12, 330);
        }
        else
        {
            _lblZTip.Location = new Point(12, abs ? 130 : 322);
            _lblZTip.Text = "B 新工序（全功能加工）切削层：\r\n" +
                "  · 绝对：只切一层，填一个 Z（相对 MCS，mm）；点「选模型点」取该点 Z（列表里有多个时取最高的那个）；\r\n" +
                "  · 增量：起始 Z、终止 Z（留空则用层数）、每层深度；起始 Z > 终止 Z 向下分层，反之向上；\r\n" +
                "    填了终止 Z 时自动按「起始→终止」分层：约 距离/每层深度 层，余量压到终止 Z，Z 保留 3 位小数；\r\n" +
                "  · 现有试验线按每层 Z 各画一遍（层间下刀暂不接）；后续再接选边曲线 / 搅拌头联动。";
            _lblZPick.Location = new Point(12, abs ? 330 : 440);
        }
    }

    /// <summary>绝对模式 = 编辑 Z 列表；增量模式 = 编辑起始 Z</summary>
    public bool IsAbsoluteZMode => SelectedProcessType == "焊接" || (_cmbZMode != null && _cmbZMode.SelectedIndex <= 0);

    /// <summary>
    /// 接收 MainForm 从 NX 模型点换算来的 MCS Z：
    ///   · 绝对模式：并入 Z 列表（去重，从高到低排序）；
    ///   · 增量模式：取该点 Z 作为起始 Z。
    /// </summary>
    public void ApplyPickedZ(double[] mcsZs)
    {
        if (mcsZs == null || mcsZs.Length == 0) return;

        if (SelectedProcessType == "焊接")
        {
            double z = Math.Round(mcsZs[0], 3);
            string zText = z.ToString("0.###", CultureInfo.InvariantCulture);
            _txtZValues.Text = zText;
            _lblZPick.Text = $"已取模型点 Z = {zText}（焊接单层，已替换）";
        }
        else if (IsAbsoluteZMode)
        {
            List<double> vals = ParseZList(_txtZValues.Text);
            vals.AddRange(mcsZs);
            List<double> merged = vals
                .Where(z => !double.IsNaN(z) && !double.IsInfinity(z))
                .Select(z => Math.Round(z, 3))
                .Distinct()
                .OrderByDescending(z => z)
                .ToList();
            string pickedText = string.Join(", ", mcsZs.Select(z => z.ToString("0.###", CultureInfo.InvariantCulture)));
            _txtZValues.Text = string.Join(", ", merged.Select(z => z.ToString("0.###", CultureInfo.InvariantCulture)));
            _lblZPick.Text = $"已取模型点 Z = {pickedText}；当前 Z 列表 = {_txtZValues.Text}（去重、从高到低）";
        }
        else
        {
            double z = Math.Round(mcsZs.Max(), 3);
            decimal d = (decimal)z;
            if (d < -10000m) d = -10000m;
            if (d > 10000m) d = 10000m;
            _txtZ0.Text = d.ToString("0.###", CultureInfo.InvariantCulture);
            _lblZPick.Text = $"已取模型点 Z = {z.ToString("0.###", CultureInfo.InvariantCulture)} → 起始 Z";
        }
    }

    private static List<double> ParseZList(string? text)
    {
        var list = new List<double>();
        if (string.IsNullOrWhiteSpace(text)) return list;

        string[] parts = text!.Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
        {
            if (double.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                list.Add(v);
        }
        return list;
    }

    /// <summary>
    /// 切削层页按工序类型切换：
    ///   平面铣        → 恒定 / 仅底面 / 用户定义 + 公共/最小/离顶/离底
    ///   型腔铣 / 等高 → 恒定 / 最优化 / 仅底面 + 每刀深度
    ///   全功能加工    → 不适用（UDOP 自己处理深度）
    /// </summary>
    private void UpdateCutLevelPage()
    {
        if (_cmbDepthType == null || _lblCutTip == null) return;

        string opType = SelectedOperationType;
        bool isPlanar = opType == "平面铣";
        bool is3D = opType == "型腔铣" || opType == "等高轮廓铣";
        bool isUser = opType == "全功能加工";
        bool showMain = isPlanar || is3D;

        if (isUser)
        {
            if (_cutNxGroup != null) _cutNxGroup.Visible = false;
            if (_cutUserPanel != null) _cutUserPanel.Visible = true;
            UpdateUserZFields();
            return;
        }
        if (_cutNxGroup != null) _cutNxGroup.Visible = true;
        if (_cutUserPanel != null) _cutUserPanel.Visible = false;

        string wanted = _cmbDepthType.SelectedItem?.ToString() ?? "恒定";
        _cmbDepthType.Items.Clear();
        if (isPlanar) _cmbDepthType.Items.AddRange(new object[] { "恒定", "仅底面", "用户定义" });
        else if (is3D) _cmbDepthType.Items.AddRange(new object[] { "恒定", "最优化", "仅底面" });
        if (_cmbDepthType.Items.Count > 0)
        {
            int idx = _cmbDepthType.Items.IndexOf(wanted);
            _cmbDepthType.SelectedIndex = idx >= 0 ? idx : 0;
        }

        _lblDepthType.Visible = _cmbDepthType.Visible = showMain;
        _lblDepth.Visible = _txtDepth.Visible = showMain;
        _lblDepth.Text = isPlanar ? "公共每刀深度 mm" : "每刀深度 mm";
        _lblMinDepth.Visible = _txtMinDepth.Visible = isPlanar;
        _lblTopDist.Visible = _txtTopDist.Visible = isPlanar;
        _lblFloorDist.Visible = _txtFloorDist.Visible = isPlanar;

        if (isPlanar)
        {
            _lblCutTip.Location = new Point(12, 324);
            _lblCutTip.Text = "平面铣切削层：\r\n" +
                "  · 恒定：按「公共每刀深度」逐层下切；\r\n" +
                "  · 仅底面：只切到底面（FloorOnly）；\r\n" +
                "  · 用户定义：用 公共 / 最小深度 / 离顶面 / 离底面 四个值控制。";
        }
        else
        {
            _lblCutTip.Location = new Point(12, 130);
            _lblCutTip.Text = "型腔铣 / 等高轮廓铣：\r\n" +
                "  · 恒定：按「每刀深度」逐层下切；\r\n" +
                "  · 最优化：由 NX 自动优化每刀深度；\r\n" +
                "  · 仅底面：只切到底面。";
        }
    }

    private Panel BuildGeometryPage()
    {
        _geoPage = new Panel { BackColor = Theme.WindowBg };
        RebuildGeometryPage();
        return _geoPage;
    }

    private string SelectedOperationType => _cmbType?.SelectedItem?.ToString() ?? "平面铣";

    /// <summary>选项页的加工类型：铣削 / 增材 / 焊接</summary>
    private string SelectedProcessType => _cmbProcessType?.SelectedItem?.ToString() ?? "铣削";

    /// <summary>
    /// 切换工序类型时清掉上一类型专用、且当前类型不再显示的几何选择，
    /// 避免隐藏的旧选择被 Apply/创建刀路继续传给 OpCreate（例：平面铣选过底面后切型腔铣，
    /// 仍把 floorTag 传给型腔铣，报“平面铣底面未设置”）。
    /// </summary>
    private void ResetTypeSpecificSelections(string newType)
    {
        if (newType != "平面铣" && (_boundaryTags.Length > 0 || Convert.ToInt32(_floorTag) != 0
                                || Convert.ToInt32(_topTag) != 0))
        {
            _boundaryTags = Array.Empty<NXOpen.Tag>();
            _boundaryText = "";
            _floorTag = default;
            _floorText = "";
            _topTag = default;
            _topText = "";
        }
        if (newType != "全功能加工" && _trajectoryTags.Length > 0)
        {
            _trajectoryTags = Array.Empty<NXOpen.Tag>();
            _trajectoryText = "";
        }
        if (newType == "平面铣" && _cutSets.Count > 0)
        {
            _cutSets.Clear();
            RefreshSets();
        }
    }

    /// <summary>
    /// 按当前「工序类型」重建几何体页。
    ///   · 平面铣        → 部件、边界（曲线/边）、底面（面）、毛坯、检查体
    ///   · 型腔铣/等高       → 部件、毛坯、检查体、切削区域（集列表）
    ///   · 全功能加工       → MCS、部件、轨迹边（选边存工序属性快照）、毛坯、检查体
    /// </summary>
    private void RebuildGeometryPage()
    {
        if (_geoPage == null) return;

        string opType = SelectedOperationType;
        bool isPlanar = opType == "平面铣";
        bool is3D = opType == "型腔铣" || opType == "等高轮廓铣";
        bool isUser = opType == "全功能加工";

        _geoPage.SuspendLayout();
        _geoPage.Controls.Clear();

        _lblMcs = null!;
        _lblBody = null!;
        _lblBlank = null!;
        _lblCheck = null!;
        _lblBoundary = null!;
        _lblFloor = null!;
        _lblTop = null!;
        _lblTrajectory = null!;
        _gridSets = null!;

        var g = Group(isPlanar ? "几何体（平面铣）" : "几何体", 0, 0, 760, isUser ? 560 : 520, out int t);

        // ---- MCS 坐标（只读，从 WORKPIECE 上级 MCS 读取）----
        int y = t;
        _lblMcs = MakeSlot(y);
        _lblMcs.Width = 520;
        _lblMcs.Font = new Font("Microsoft YaHei UI", 8.25F);
        _lblMcs.Text = string.IsNullOrEmpty(_mcsText) ? "未读取" : _mcsText;
        if (!string.IsNullOrEmpty(_mcsText)) _lblMcs.ForeColor = Theme.Text;
        g.Controls.Add(RowLabel("MCS坐标", 12, y));
        g.Controls.Add(_lblMcs);
        y += 46;

        // ---- 部件 ----
        // 已有 WORKPIECE 部件：只读显示，不显示「选择」；读出来是空的才给选。
        _lblBody = MakeSlot(y);
        if (_bodyLocked)
        {
            _lblBody.Width = 520;
        }
        else
        {
            var b1 = MakePickButton(y, "选择");
            b1.Click += (_, _) => BodySelectRequested?.Invoke(this, EventArgs.Empty);
            g.Controls.Add(b1);
        }
        g.Controls.Add(RowLabel("部件", 12, y));
        g.Controls.Add(_lblBody);
        if (!string.IsNullOrEmpty(_bodyText))
        {
            _lblBody.Text = _bodyText;
            _lblBody.ForeColor = Theme.Text;
        }
        y += 46;

        if (isPlanar)
        {
            // ---- 边界（曲线/边）----
            _lblBoundary = MakeSlot(y);
            var bb = MakePickButton(y, "选择");
            bb.Click += (_, _) => BoundarySelectRequested?.Invoke(this, EventArgs.Empty);
            g.Controls.Add(RowLabel("边界（曲线）", 12, y));
            g.Controls.Add(_lblBoundary);
            g.Controls.Add(bb);
            if (!string.IsNullOrEmpty(_boundaryText))
            {
                _lblBoundary.Text = _boundaryText;
                _lblBoundary.ForeColor = Theme.Text;
            }
            y += 46;

            // ---- 底面（面）----
            _lblFloor = MakeSlot(y);
            var bf = MakePickButton(y, "选择");
            bf.Click += (_, _) => FloorSelectRequested?.Invoke(this, EventArgs.Empty);
            g.Controls.Add(RowLabel("底面（面）", 12, y));
            g.Controls.Add(_lblFloor);
            g.Controls.Add(bf);
            if (!string.IsNullOrEmpty(_floorText))
            {
                _lblFloor.Text = _floorText;
                _lblFloor.ForeColor = Theme.Text;
            }
            y += 46;

            // ---- 顶面（面）= 顶部平面（刀路 Z 顶点）----
            // NX 平面铣没有独立 TopPlane 属性：顶面通过部件边界的“平面: 指定”给出
            // （BoundarySet.Plane + PlaneType=UserDefined），底面是 Geometry.FloorPlane；
            // 两者分开 + 恒定每刀深度才能自动分层（用户录制件 Record底面和顶面.cs 实证）。
            _lblTop = MakeSlot(y);
            var bt2 = MakePickButton(y, "选择");
            bt2.Click += (_, _) => TopSelectRequested?.Invoke(this, EventArgs.Empty);
            g.Controls.Add(RowLabel("顶面（面）", 12, y));
            g.Controls.Add(_lblTop);
            g.Controls.Add(bt2);
            if (!string.IsNullOrEmpty(_topText))
            {
                _lblTop.Text = _topText;
                _lblTop.ForeColor = Theme.Text;
            }
            y += 46;

            // 刀具侧（NX 平面铣边界语义：开=刀具中心压线；左侧/右侧=相切偏置到线的一侧）
            // 默认「左侧」保持既有行为（边界左/相切），不改变现有平面铣生成结果
            _cmbToolSide = MakeToolSideCombo(y, "左侧");
            g.Controls.Add(RowLabel("刀具侧", 12, y));
            g.Controls.Add(_cmbToolSide);
            y += 46;
        }

        if (isUser)
        {
            // ---- 轨迹边（边/曲线）→ 创建时离散写入工序属性快照 ----
            _lblTrajectory = MakeSlot(y);
            var bt = MakePickButton(y, "选边");
            bt.Click += (_, _) => TrajectorySelectRequested?.Invoke(this, EventArgs.Empty);
            var bc = new Button
            {
                Text = "清除",
                Location = new Point(676, y + 2),
                Size = new Size(76, 30),
                UseVisualStyleBackColor = true
            };
            bc.Click += (_, _) =>
            {
                _trajectoryTags = Array.Empty<NXOpen.Tag>();
                _trajectoryText = "";
                if (_lblTrajectory != null)
                {
                    _lblTrajectory.Text = "未选择";
                    _lblTrajectory.ForeColor = Theme.TextMuted;
                }
            };
            g.Controls.Add(RowLabel("轨迹边（边/曲线）", 12, y));
            g.Controls.Add(_lblTrajectory);
            g.Controls.Add(bt);
            g.Controls.Add(bc);
            if (!string.IsNullOrEmpty(_trajectoryText))
            {
                _lblTrajectory.Text = _trajectoryText;
                _lblTrajectory.ForeColor = Theme.Text;
            }
            y += 46;

            // 刀具侧（同 NX 平面铣：全功能加工轨迹边按此偏置刀具中心；默认「开」保持现状=刀具中心压线）
            _cmbToolSide = MakeToolSideCombo(y, "开");
            g.Controls.Add(RowLabel("刀具侧", 12, y));
            g.Controls.Add(_cmbToolSide);
            y += 46;
        }

        if (isUser)
        {
            // ---- 切削区域（集列表；先收集面，MILL_AREA 几何组后续接入）----
            BuildCutAreaGrid(g, y, 90);
            y += 100;
        }

        // ---- 毛坯 ----
        _lblBlank = MakeSlot(y);
        var b2 = MakePickButton(y, "选择");
        b2.Click += (_, _) => BlankSelectRequested?.Invoke(this, EventArgs.Empty);
        g.Controls.Add(RowLabel("毛坯", 12, y));
        g.Controls.Add(_lblBlank);
        g.Controls.Add(b2);
        if (!string.IsNullOrEmpty(_blankText))
        {
            _lblBlank.Text = _blankText;
            _lblBlank.ForeColor = Theme.Text;
        }
        y += 46;

        // ---- 检查体 ----
        _lblCheck = MakeSlot(y);
        var b3 = MakePickButton(y, "选择");
        b3.Click += (_, _) => CheckSelectRequested?.Invoke(this, EventArgs.Empty);
        g.Controls.Add(RowLabel("检查体", 12, y));
        g.Controls.Add(_lblCheck);
        g.Controls.Add(b3);
        if (!string.IsNullOrEmpty(_checkText))
        {
            _lblCheck.Text = _checkText;
            _lblCheck.ForeColor = Theme.Text;
        }
        y += 56;

        int tipY;
        if (is3D)
        {
            BuildCutAreaGrid(g, y, 130);
            tipY = y + 140;
        }
        else
        {
            tipY = y + 10;
        }

        string partLine = _bodyLocked
            ? "  部件：沿用 WORKPIECE 已有部件（不用再选）\r\n"
            : "  部件：WORKPIECE 没有部件，请选择实体\r\n";
        string tipText;
        if (isPlanar)
        {
            tipText = "平面铣：\r\n" +
                      "  MCS：只读（读取 WORKPIECE 上级的 MCS）\r\n" +
                      partLine +
                      "  边界：选曲线 / 边（要加工的轮廓）\r\n" +
                      "  底面：选一个面（决定 Z 深度）\r\n" +
                      "  毛坯：沿用 WORKPIECE 已有毛坯；都没有才自动块（四周 5mm）\r\n" +
                      "  检查体：避让几何，可不选";
        }
        else if (is3D)
        {
            tipText = "3D 工序：\r\n" +
                      "  MCS：只读（读取 WORKPIECE 上级的 MCS）\r\n" +
                      partLine +
                      "  毛坯：沿用 WORKPIECE 已有毛坯；都没有才自动块（四周 5mm）\r\n" +
                      "  检查体：避让几何，可不选\r\n" +
                      "  切削区域：每个「集」是一组面";
        }
        else
        {
            tipText = "全功能加工：\r\n" +
                      "  MCS：只读（读取 WORKPIECE 上级的 MCS）\r\n" +
                      partLine +
                      "  轨迹边：选边后创建时写入工序属性快照（v1 必须选，不再画试验线）；切削区域：待接\r\n" +
                      "  毛坯 / 检查体：沿用 WORKPIECE 已有；没有毛坯才自动块（四周 5mm）";
        }

        var tip = new Label
        {
            Text = tipText,
            AutoSize = true,
            Location = new Point(12, tipY),
            ForeColor = Theme.TextMuted
        };
        g.Controls.Add(tip);

        _geoPage.Controls.Add(g);
        CalcInput.Hook(_geoPage);
        _geoPage.ResumeLayout();
    }

    /// <summary>切削区域（面集列表）：全功能加工和 3D 工序共用；每个「集」是一组面</summary>
    private void BuildCutAreaGrid(Panel g, int y, int height)
    {
        g.Controls.Add(RowLabel("切削区域", 12, y));

        _gridSets = new DataGridView
        {
            Location = new Point(150, y),
            Size = new Size(430, height),
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            ReadOnly = true,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        _gridSets.Columns.Add("cSet", "集");
        _gridSets.Columns.Add("cCount", "项数");
        _gridSets.Columns[0].FillWeight = 40;
        _gridSets.Columns[1].FillWeight = 60;
        g.Controls.Add(_gridSets);
        RefreshSets();

        var btnAdd = new Button { Text = "添加集", Location = new Point(590, y), Size = new Size(80, 30), UseVisualStyleBackColor = true };
        btnAdd.Click += (_, _) => FacesSelectRequested?.Invoke(this, EventArgs.Empty);

        var btnDel = new Button { Text = "删除集", Location = new Point(590, y + 36), Size = new Size(80, 30), UseVisualStyleBackColor = true };
        btnDel.Click += (_, _) => RemoveSelectedSet();

        g.Controls.Add(btnAdd);
        g.Controls.Add(btnDel);
    }

    /// <summary>一行里用来显示"已选择 xxx"的文本框样式标签</summary>
    private Label MakeSlot(int y) => new()
    {
        Text = "未选择",
        Location = new Point(150, y + 4),
        Size = new Size(430, 26),
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Color.White,
        ForeColor = Theme.TextMuted,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(6, 0, 0, 0)
    };

    /// <summary>刀具侧下拉：开（刀具中心）/ 左侧 / 右侧；仅平面铣与全功能加工使用</summary>
    private ComboBox MakeToolSideCombo(int y, string defaultSide)
    {
        var cb = new ComboBox
        {
            Location = new Point(430, y + 2),
            Size = new Size(300, 28),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        cb.Items.AddRange(new object[] { "开", "左侧", "右侧" });
        cb.SelectedItem = defaultSide;
        return cb;
    }

    private Button MakePickButton(int y, string text) => new()
    {
        Text = text,
        Location = new Point(590, y + 2),
        Size = new Size(80, 30),
        UseVisualStyleBackColor = true
    };

    /// <summary>回填只读 MCS 坐标（WORKPIECE 上级 MCS）</summary>
    public void SetMcsText(string text)
    {
        _mcsText = text ?? "";
        if (_lblMcs != null)
        {
            _lblMcs.Text = string.IsNullOrEmpty(_mcsText) ? "未读取" : _mcsText;
            _lblMcs.ForeColor = string.IsNullOrEmpty(_mcsText) ? Theme.TextMuted : Theme.Text;
        }
    }

    /// <summary>回填毛坯</summary>
    public void SetBlank(NXOpen.Tag tag, string text)
    {
        _blankTag = tag;
        _blankText = text;
        if (_lblBlank != null) { _lblBlank.Text = text; _lblBlank.ForeColor = Theme.Text; }
    }

    /// <summary>回填检查体</summary>
    public void SetCheck(NXOpen.Tag tag, string text)
    {
        _checkTag = tag;
        _checkText = text;
        if (_lblCheck != null) { _lblCheck.Text = text; _lblCheck.ForeColor = Theme.Text; }
    }

    /// <summary>回填边界（曲线/边）</summary>
    public void SetBoundary(NXOpen.Tag[] tags, string text)
    {
        _boundaryTags = tags ?? Array.Empty<NXOpen.Tag>();
        _boundaryText = text;
        if (_lblBoundary != null) { _lblBoundary.Text = text; _lblBoundary.ForeColor = Theme.Text; }
    }

    /// <summary>回填底面（面）</summary>
    public void SetFloor(NXOpen.Tag tag, string text)
    {
        _floorTag = tag;
        _floorText = text;
        if (_lblFloor != null) { _lblFloor.Text = text; _lblFloor.ForeColor = Theme.Text; }
    }

    /// <summary>回填顶面（面）= 平面铣的顶部平面（刀路 Z 顶点）</summary>
    public void SetTop(NXOpen.Tag tag, string text)
    {
        _topTag = tag;
        _topText = text;
        if (_lblTop != null) { _lblTop.Text = text; _lblTop.ForeColor = Theme.Text; }
    }

    /// <summary>回填轨迹边（全功能加工，创建时离散写入工序属性快照）</summary>
    public void SetTrajectory(NXOpen.Tag[] tags, string text)
    {
        _trajectoryTags = tags ?? Array.Empty<NXOpen.Tag>();
        _trajectoryText = text;
        if (_lblTrajectory != null)
        {
            _lblTrajectory.Text = string.IsNullOrEmpty(_trajectoryText) ? "未选择" : _trajectoryText;
            _lblTrajectory.ForeColor = string.IsNullOrEmpty(_trajectoryText) ? Theme.TextMuted : Theme.Text;
        }
    }

    /// <summary>边界（平面铣）—— 窗口关闭后仍可用</summary>
    public NXOpen.Tag[] LastBoundaryTags { get; private set; } = Array.Empty<NXOpen.Tag>();

    /// <summary>底面（平面铣）—— Tag</summary>
    public NXOpen.Tag LastFloorTag { get; private set; }

    /// <summary>顶面（平面铣顶部平面 = 刀路 Z 顶点）—— Tag</summary>
    public NXOpen.Tag LastTopTag { get; private set; }

    /// <summary>轨迹边（全功能加工，创建时写入工序属性快照）—— 窗口关闭后仍可用</summary>
    public NXOpen.Tag[] LastTrajectoryTags { get; private set; } = Array.Empty<NXOpen.Tag>();

    /// <summary>毛坯 Tag（窗口关闭后仍可用）</summary>
    public NXOpen.Tag LastBlankTag { get; private set; }

    /// <summary>检查体 Tag</summary>
    public NXOpen.Tag LastCheckTag { get; private set; }

    /// <summary>添加一个集（由 MainForm 选完面后调用）</summary>
    public void AddCutSet(NXOpen.Tag[] faces)
    {
        if (faces == null || faces.Length == 0) return;

        _cutSets.Add(faces);
        RefreshSets();
    }

    private void RemoveSelectedSet()
    {
        if (_gridSets.CurrentRow == null) return;

        int i = _gridSets.CurrentRow.Index;
        if (i < 0 || i >= _cutSets.Count) return;

        _cutSets.RemoveAt(i);
        RefreshSets();
    }

    private void RefreshSets()
    {
        if (_gridSets == null) return;

        _gridSets.Rows.Clear();
        for (int i = 0; i < _cutSets.Count; i++)
            _gridSets.Rows.Add($"{i + 1}", _cutSets[i].Length);
    }

    /// <summary>切削面积的所有集（窗口关闭后仍可用）</summary>
    public List<NXOpen.Tag[]> LastCutSets { get; private set; } = new();

    private Panel BuildFeedPage()
    {
        var page = new Panel { BackColor = Theme.WindowBg };

        var g = Group("进给率和速度", 0, 0, 760, 470, out int t);

        // ---- 刀具直径：下拉选刀具库里的刀，直径从刀名解析 ----
        _cmbDc = new ComboBox
        {
            Location = new Point(430, t),
            Size = new Size(300, 28),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _cmbDc.SelectedIndexChanged += (_, _) =>
        {
            string name = _cmbDc.SelectedItem?.ToString() ?? "";
            double d = DiameterOf(name);
            _dc = d;

            // 刀具库里存了工艺参数就带出来（没存的保持原值）
            if (_defs.TryGetValue(name, out ToolDef? def) && def != null)
            {
                if (def.SurfaceSpeed is double vc && vc > 0)
                    _txtVc.Text = vc.ToString("0.##");

                if (def.FeedPerTooth is double fz && fz > 0)
                    _txtFz.Text = fz.ToString("0.###");

                if (def.Flutes is double z && z > 0)
                    _txtZ.Text = z.ToString("0.#");
            }

            // 同步到「主要」页的刀具下拉，避免两处不一致
            if (name.Length > 0 && _cmbTool.Items.Contains(name) &&
                !Equals(_cmbTool.SelectedItem, name))
            {
                _cmbTool.SelectedItem = name;
            }
        };

        // ---- 线速度 / 每齿进给 / 刃数 ----
        _txtVc = MakeText(430, t + 42, 300, "0");
        _txtFz = MakeText(430, t + 84, 300, "0.0");
        _txtZ = MakeText(430, t + 126, 300, "2");

        // ---- 转速 / 进给 ----
        _txtRpm = MakeText(430, t + 168, 300, "3000");
        _txtFeed = MakeText(430, t + 210, 300, "1000");

        g.Controls.Add(RowLabel("刀具（直径来源）", 12, t));
        g.Controls.Add(_cmbDc);

        g.Controls.Add(RowLabel("线速度 vc m/min", 12, t + 42));
        g.Controls.Add(_txtVc);

        g.Controls.Add(RowLabel("每齿进给 fz mm/t", 12, t + 84));
        g.Controls.Add(_txtFz);

        g.Controls.Add(RowLabel("刃数 z", 12, t + 126));
        g.Controls.Add(_txtZ);

        g.Controls.Add(RowLabel("主轴转速 n rpm", 12, t + 168));
        g.Controls.Add(_txtRpm);

        g.Controls.Add(RowLabel("切削进给 vf mm/min", 12, t + 210));
        g.Controls.Add(_txtFeed);

        var btnCalc = new Button
        {
            Text = "按线速度计算转速/进给",
            Location = new Point(430, t + 254),
            Size = new Size(300, 34),
            UseVisualStyleBackColor = true
        };
        btnCalc.Click += (_, _) => CalculateSpeedFeed();
        g.Controls.Add(btnCalc);

        var tip = new Label
        {
            Text = "n = 1000 × vc / (π × DC)        vf = n × fz × z\r\n" +
                   "选刀时会按刀名自动填直径（如 D6 → 6）；线速度和每齿进给可用刀具库里的值",
            AutoSize = true,
            Location = new Point(12, t + 300),
            ForeColor = Theme.TextMuted
        };
        g.Controls.Add(tip);

        page.Controls.Add(g);
        return page;
    }



    /// <summary>
    /// 取刀具直径：优先用刀具库里存的实际直径，
    /// 库里没有（比如部件里原有的刀）再从刀名解析（D6 → 6）。
    /// </summary>
    private double DiameterOf(string name)
    {
        if (!string.IsNullOrWhiteSpace(name) &&
            _defs.TryGetValue(name, out ToolDef? def) && def != null && def.Diameter > 0)
            return def.Diameter;

        return ParseDiameterFromToolName(name);
    }

    /// <summary>从刀名里解析直径：D6 → 6、D63 → 63、D6.5 → 6.5</summary>
    private static double ParseDiameterFromToolName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;

        var m = System.Text.RegularExpressions.Regex.Match(
            name, @"[Dd]\s*(\d+(?:\.\d+)?)");

        if (m.Success && double.TryParse(m.Groups[1].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double d))
            return d;

        return 0;
    }

    /// <summary>造一个右对齐的纯文本框</summary>
    private static TextBox MakeText(int x, int y, int w, string text)
    {
        return new TextBox
        {
            Location = new Point(x, y),
            Size = new Size(w, 26),
            Text = text,
            TextAlign = HorizontalAlignment.Right
        };
    }

    /// <summary>把文本框里的内容解析成数字，解析不出就用默认值</summary>
    private static decimal ParseDec(string? text, decimal fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;

        if (decimal.TryParse(text.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.CurrentCulture, out decimal v))
            return v;

        if (decimal.TryParse(text.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v))
            return v;

        return fallback;
    }

    /// <summary>解析文本框里的数值，并夹到允许范围内（替代原来 NumericUpDown 的 Min/Max）</summary>
    private static decimal ParseDecInRange(string? text, decimal fallback, decimal min, decimal max)
    {
        decimal v = ParseDec(text, fallback);
        if (v < min) v = min;
        if (v > max) v = max;
        return v;
    }

    /// <summary>
    /// 按「线速度 + 每齿进给 + 刃数 + 直径」算转速和进给。
    ///
    ///   n  = 1000 × vc / (π × DC)
    ///   vf = n × fz × z
    ///
    /// 公式来自住友《技术指导资料》立铣刀加工篇 N19（见项目文档 28.5）。
    /// </summary>
    private void CalculateSpeedFeed()
    {
        double dc = _dc;
        if (dc <= 0)
        {
            MessageBox.Show("请先在「刀具」下拉里选择一把刀（直径从刀名解析，如 D6 → 6mm）。",
                "缺少刀具", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        double vc = (double)ParseDec(_txtVc.Text, 0);
        double fz = (double)ParseDec(_txtFz.Text, 0);
        double z = (double)ParseDec(_txtZ.Text, 2);

        if (vc <= 0 || fz <= 0)
        {
            MessageBox.Show("线速度 vc 和每齿进给 fz 都要大于 0。", "缺少参数",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        double n = 1000.0 * vc / (Math.PI * dc);
        double vf = n * fz * z;

        _txtRpm.Text = Math.Round(n).ToString("0");
        _txtFeed.Text = Math.Round(vf).ToString("0");
    }

    private Panel BuildTipPage(string title, string text)
    {
        var page = new Panel { BackColor = Theme.WindowBg };
        var g = Group(title, 0, 0, 760, 120, out int t);
        g.Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(12, t), ForeColor = Theme.TextMuted });
        page.Controls.Add(g);
        return page;
    }

    /// <summary>
    /// 非切削移动（全功能加工 + 平面铣/型腔铣/等高轮廓铣）：NX 风格「进刀」「退刀」「安全/进给」三组。
    /// v3 契约为准：类型/参数随 OpCreate 写入 TRT_ENGAGE_* / TRT_RETRACT_* 属性（TRT_PLAN_VERSION=3）；
    /// 旧 v2 属性仍由 OpCreate 用旧字段默认值继续写，保持 v2 兼容。这里没有回填已有工序路径。
    /// </summary>
    private Panel BuildNonCuttingPage()
    {
        // 内容较高：小屏（窗口被 ClampToScreen 压缩）时允许滚动，避免底部输入/说明被裁掉
        var page = new Panel { BackColor = Theme.WindowBg, AutoScroll = true };

        // ================= 进刀 =================
        var gEngage = Group("进刀", 0, 0, 720, 412, out int te);
        int ye = te;

        _cmbClosedEntry = MakeCombo(330, ye, 360);
        _cmbClosedEntry.Items.AddRange(new object[] { "与开放区域相同", "螺旋", "沿形状斜进刀", "插削", "无" });
        _cmbClosedEntry.SelectedIndex = 1;   // 默认 螺旋
        gEngage.Controls.Add(RowLabel("封闭区域进刀类型", 12, ye));
        gEngage.Controls.Add(_cmbClosedEntry);
        ye += 40;

        _cmbOpenEntry = MakeCombo(330, ye, 360);
        _cmbOpenEntry.Items.AddRange(new object[] { "与封闭区域相同", "线性", "线性-相对于切削", "圆弧", "无" });
        _cmbOpenEntry.SelectedIndex = 3;     // 默认 圆弧
        gEngage.Controls.Add(RowLabel("开放区域进刀类型", 12, ye));
        gEngage.Controls.Add(_cmbOpenEntry);
        ye += 40;

        _txtEngageHelixDiameter = MakeText(330, ye, 200, "90");
        _cmbEngageHelixDiameterUnit = MakeUnitCombo(538, ye, 120, true);
        gEngage.Controls.Add(RowLabel("螺旋直径", 12, ye));
        gEngage.Controls.Add(_txtEngageHelixDiameter);
        gEngage.Controls.Add(_cmbEngageHelixDiameterUnit);
        ye += 40;

        _txtEngageRampAngle = MakeText(330, ye, 360, "15");
        gEngage.Controls.Add(RowLabel("斜坡角 (°)", 12, ye));
        gEngage.Controls.Add(_txtEngageRampAngle);
        ye += 40;

        _txtEngageHeight = MakeText(330, ye, 360, "3");
        gEngage.Controls.Add(RowLabel("高度 (mm)", 12, ye));
        gEngage.Controls.Add(_txtEngageHeight);
        ye += 40;

        _cmbEngageHeightFrom = MakeCombo(330, ye, 200);
        _cmbEngageHeightFrom.Items.AddRange(new object[] { "前一层", "当前层" });
        _cmbEngageHeightFrom.SelectedIndex = 0;
        gEngage.Controls.Add(RowLabel("高度起点", 12, ye));
        gEngage.Controls.Add(_cmbEngageHeightFrom);
        ye += 40;

        _txtEngageArcRadius = MakeText(330, ye, 200, "50");
        _cmbEngageArcRadiusUnit = MakeUnitCombo(538, ye, 120, true);
        gEngage.Controls.Add(RowLabel("圆弧半径", 12, ye));
        gEngage.Controls.Add(_txtEngageArcRadius);
        gEngage.Controls.Add(_cmbEngageArcRadiusUnit);
        ye += 40;

        _txtEngageArcAngle = MakeText(330, ye, 360, "90");
        gEngage.Controls.Add(RowLabel("圆弧角度 (°)", 12, ye));
        gEngage.Controls.Add(_txtEngageArcAngle);
        ye += 40;

        _txtEngageLeadLength = MakeText(330, ye, 200, "5");
        _cmbEngageLeadLengthUnit = MakeUnitCombo(538, ye, 120, false);
        gEngage.Controls.Add(RowLabel("开放线性长度", 12, ye));
        gEngage.Controls.Add(_txtEngageLeadLength);
        gEngage.Controls.Add(_cmbEngageLeadLengthUnit);

        // ================= 退刀 =================
        var gRetract = Group("退刀", 0, 420, 720, 252, out int tr);
        int yr = tr;

        _cmbRetractType = MakeCombo(330, yr, 360);
        _cmbRetractType.Items.AddRange(new object[] { "与进刀相同", "线性", "圆弧", "抬刀" });
        _cmbRetractType.SelectedIndex = 0;
        gRetract.Controls.Add(RowLabel("退刀类型", 12, yr));
        gRetract.Controls.Add(_cmbRetractType);
        yr += 40;

        _cmbRetractFinalType = MakeCombo(330, yr, 360);
        _cmbRetractFinalType.Items.AddRange(new object[] { "与退刀相同", "抬刀" });
        _cmbRetractFinalType.SelectedIndex = 0;
        gRetract.Controls.Add(RowLabel("最终退刀类型", 12, yr));
        gRetract.Controls.Add(_cmbRetractFinalType);
        yr += 40;

        _txtRetractLength = MakeText(330, yr, 200, "5");
        _cmbRetractLengthUnit = MakeUnitCombo(538, yr, 120, false);
        gRetract.Controls.Add(RowLabel("线性退刀长度", 12, yr));
        gRetract.Controls.Add(_txtRetractLength);
        gRetract.Controls.Add(_cmbRetractLengthUnit);
        yr += 40;

        _txtRetractArcRadius = MakeText(330, yr, 200, "50");
        _cmbRetractArcRadiusUnit = MakeUnitCombo(538, yr, 120, true);
        gRetract.Controls.Add(RowLabel("圆弧退刀半径", 12, yr));
        gRetract.Controls.Add(_txtRetractArcRadius);
        gRetract.Controls.Add(_cmbRetractArcRadiusUnit);
        yr += 40;

        _txtRetractArcAngle = MakeText(330, yr, 360, "90");
        gRetract.Controls.Add(RowLabel("圆弧退刀角度 (°)", 12, yr));
        gRetract.Controls.Add(_txtRetractArcAngle);

        // ================= 安全 / 进给 =================
        var gSafe = Group("安全/进给", 0, 680, 720, 172, out int ts);
        int ys = ts;

        _txtSafeClearance = MakeText(330, ys, 360, "10");
        gSafe.Controls.Add(RowLabel("安全高度 (mm)（最高切削层 Z + 该值）", 12, ys));
        gSafe.Controls.Add(_txtSafeClearance);
        ys += 40;

        _txtPlungeFeed = MakeText(330, ys, 360, "0");
        gSafe.Controls.Add(RowLabel("下刀进给 (mm/min，0=沿用 NX)", 12, ys));
        gSafe.Controls.Add(_txtPlungeFeed);
        ys += 40;

        _txtLeadFeed = MakeText(330, ys, 360, "0");
        gSafe.Controls.Add(RowLabel("切入进给 (mm/min，0=沿用 NX)", 12, ys));
        gSafe.Controls.Add(_txtLeadFeed);

        // 类型联动：切换时刷新相关字段 Enabled（初始也刷新一次）
        _cmbClosedEntry.SelectedIndexChanged += (_, _) => UpdateNonCuttingEnabled();
        _cmbOpenEntry.SelectedIndexChanged += (_, _) => UpdateNonCuttingEnabled();
        _cmbRetractType.SelectedIndexChanged += (_, _) => UpdateNonCuttingEnabled();
        _cmbRetractFinalType.SelectedIndexChanged += (_, _) => UpdateNonCuttingEnabled();

        var tip = new Label
        {
            Text = "非切削移动（全功能加工 + 平面铣/型腔铣/等高轮廓铣）：\r\n" +
                   "  · 进刀：封闭 与开放区域相同/螺旋/沿形状斜进刀/插削/无；开放 与封闭区域相同/线性/线性-相对于切削/圆弧/无；\r\n" +
                   "  · 退刀：与进刀相同/线性/圆弧/抬刀；最终退刀：与退刀相同/抬刀；\r\n" +
                   "  · 单位「刀具%」= 刀具直径百分比（TOOL_PERCENT），「mm」= MM；\r\n" +
                   "  · 全功能加工写属性（TRT_PLAN_VERSION=3，旧属性继续写）由 TRT_UDOP 生成；平面铣/型腔铣/等高轮廓铣创建时写 NX 原生 NonCuttingBuilder；\r\n" +
                   "  · 安全：全功能加工 = 最高层 Z + 安全高度；原生模板 = 自动安全平面 + 安全距离；进给 0 = 沿用 NX；灰显 = 当前类型不生效。",
            AutoSize = true,
            MaximumSize = new Size(700, 0),
            Location = new Point(12, 860),
            ForeColor = Theme.TextMuted
        };

        page.Controls.Add(gEngage);
        page.Controls.Add(gRetract);
        page.Controls.Add(gSafe);
        page.Controls.Add(tip);
        UpdateNonCuttingEnabled();
        return page;
    }

    /// <summary>造一个只读下拉（DropDownList）</summary>
    private static ComboBox MakeCombo(int x, int y, int w)
    {
        return new ComboBox
        {
            Location = new Point(x, y),
            Size = new Size(w, 28),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
    }

    /// <summary>造一个单位下拉：显示 "刀具%" / "mm"；percentFirst=true 时默认 刀具%，否则默认 mm</summary>
    private static ComboBox MakeUnitCombo(int x, int y, int w, bool percentFirst)
    {
        var cmb = new ComboBox
        {
            Location = new Point(x, y + 1),
            Size = new Size(w, 28),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        cmb.Items.AddRange(percentFirst ? new object[] { "刀具%", "mm" } : new object[] { "mm", "刀具%" });
        cmb.SelectedIndex = 0;
        return cmb;
    }

    /// <summary>单位下拉选中项 → 契约属性值（"MM" / "TOOL_PERCENT"）</summary>
    private static string UnitToAttr(ComboBox? cmb)
    {
        string s = cmb?.SelectedItem?.ToString() ?? "";
        if (s == "mm" || s.Equals("MM", StringComparison.OrdinalIgnoreCase) || s == "毫米") return "MM";
        if (s == "刀具%" || s == "%" || s == "TOOL_PERCENT") return "TOOL_PERCENT";
        return "TOOL_PERCENT";
    }

    /// <summary>
    /// 按当前选中的进刀 / 退刀类型启用或禁用相关字段（灰显=当前类型下不生效）。
    /// 进刀：封闭/开放类型先解析「与开放区域相同 / 与封闭区域相同」得到有效类型；
    ///   螺旋 → 螺旋直径/斜坡角/高度/高度起点；沿形状斜进刀 → 斜坡角/高度/高度起点；插削 → 高度/高度起点；
    ///   圆弧 → 圆弧半径/圆弧角度/高度；线性、线性-相对于切削 → 开放线性长度/高度；无 → 不启用任何字段。
    /// 退刀：线性 → 线性退刀长度；圆弧 → 圆弧退刀半径/圆弧退刀角度；与进刀相同、抬刀 → 退刀数值禁用。
    /// </summary>
    private void UpdateNonCuttingEnabled()
    {
        if (_cmbClosedEntry == null || _cmbOpenEntry == null || _cmbRetractType == null) return;

        string closed = _cmbClosedEntry.SelectedItem?.ToString() ?? "螺旋";
        string open = _cmbOpenEntry.SelectedItem?.ToString() ?? "圆弧";
        string effClosed = closed == "与开放区域相同" ? open : closed;
        string effOpen = open == "与封闭区域相同" ? closed : open;

        bool effIn(params string[] kinds) => kinds.Contains(effClosed) || kinds.Contains(effOpen);

        bool helix = effIn("螺旋");
        bool ramp = effIn("螺旋", "沿形状斜进刀");
        bool height = effIn("螺旋", "沿形状斜进刀", "插削", "圆弧", "线性", "线性-相对于切削");
        bool arc = effIn("圆弧");
        bool lead = effIn("线性", "线性-相对于切削");

        SetCtrlEnabled(_txtEngageHelixDiameter, helix);
        SetCtrlEnabled(_cmbEngageHelixDiameterUnit, helix);
        SetCtrlEnabled(_txtEngageRampAngle, ramp);
        SetCtrlEnabled(_txtEngageHeight, height);
        SetCtrlEnabled(_cmbEngageHeightFrom, height);
        SetCtrlEnabled(_txtEngageArcRadius, arc);
        SetCtrlEnabled(_cmbEngageArcRadiusUnit, arc);
        SetCtrlEnabled(_txtEngageArcAngle, arc);
        SetCtrlEnabled(_txtEngageLeadLength, lead);
        SetCtrlEnabled(_cmbEngageLeadLengthUnit, lead);

        string retract = _cmbRetractType.SelectedItem?.ToString() ?? "与进刀相同";
        bool retractLinear = retract == "线性";
        bool retractArc = retract == "圆弧";
        SetCtrlEnabled(_txtRetractLength, retractLinear);
        SetCtrlEnabled(_cmbRetractLengthUnit, retractLinear);
        SetCtrlEnabled(_txtRetractArcRadius, retractArc);
        SetCtrlEnabled(_cmbRetractArcRadiusUnit, retractArc);
        SetCtrlEnabled(_txtRetractArcAngle, retractArc);
    }

    private static void SetCtrlEnabled(Control? c, bool enabled)
    {
        if (c != null) c.Enabled = enabled;
    }

    /// <summary>选项页：加工类型（铣削 / 增材 / 焊接）</summary>
    private Panel BuildOptionsPage()
    {
        var page = new Panel { BackColor = Theme.WindowBg };
        var g = Group("选项", 0, 0, 760, 420, out int t);
        int y = t;

        _cmbProcessType = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbProcessType.Items.AddRange(new object[] { "铣削", "增材", "焊接" });
        _cmbProcessType.SelectedIndex = 0;
        g.Controls.Add(RowLabel("加工类型", 12, y));
        g.Controls.Add(_cmbProcessType);
        y += 46;

        g.Controls.Add(new Label
        {
            Text = "加工类型：\r\n" +
                   "  · 铣削 / 增材：切削层可设多层（绝对 Z 列表 / 增量）；\r\n" +
                   "  · 焊接（FSW）：只有一层刀路，全功能加工的切削层只取一个 Z；\r\n" +
                   "  · 平面铣 / 型腔铣 / 等高仍使用 NX 自己的切削层；\r\n" +
                   "  · 工序名称、程序组、方法组等后续版本接入。",
            AutoSize = true,
            MaximumSize = new Size(720, 0),
            Location = new Point(12, y),
            ForeColor = Theme.TextMuted
        });
        _cmbProcessType.SelectedIndexChanged += (_, _) => OnProcessTypeChanged();
        page.Controls.Add(g);
        return page;
    }

    private void OnProcessTypeChanged()
    {
        if (SelectedProcessType == "焊接")
        {
            List<double> zs = ParseZList(_txtZValues.Text);
            if (zs.Count > 1)
                _txtZValues.Text = zs[0].ToString("0.###", CultureInfo.InvariantCulture);
        }
        if (_lblZPick != null) _lblZPick.Text = "尚未从模型选点。";
        UpdateCutLevelPage();
    }

    // ==================================================================
    // 外部接口
    // ==================================================================
    public void SetTools(IEnumerable<string> names, IEnumerable<ToolDef>? defs = null)
    {
        _defs.Clear();
        if (defs != null)
        {
            foreach (ToolDef d in defs)
                if (!string.IsNullOrWhiteSpace(d.Name)) _defs[d.Name] = d;
        }

        _cmbTool.Items.Clear();
        foreach (string n in names) _cmbTool.Items.Add(n);
        if (_cmbTool.Items.Count > 0) _cmbTool.SelectedIndex = 0;

        // 直径下拉用同一份刀具清单
        if (_cmbDc != null)
        {
            _cmbDc.Items.Clear();
            foreach (object o in _cmbTool.Items) _cmbDc.Items.Add(o);
            if (_cmbDc.Items.Count > 0) _cmbDc.SelectedIndex = _cmbTool.SelectedIndex;
        }
    }

    public string SelectedToolName => _cmbTool.SelectedItem?.ToString() ?? "";

    public void SetBodyText(string t)
    {
        _bodyText = t;
        _lblBody.Text = t;
        _lblBody.ForeColor = t == "未选择" ? Theme.TextMuted : Theme.Text;
    }

    /// <summary>
    /// 从 WORKPIECE 读到了部件：只读显示，不显示「选择」按钮。
    /// 重建几何体页把按钮去掉（保留已填的 MCS/毛坯/边界等字段）。
    /// </summary>
    public void SetBodyFromWorkpiece(string t)
    {
        _bodyText = t;
        _bodyLocked = true;
        if (_geoPage != null)
        {
            RebuildGeometryPage();
        }
        else if (_lblBody != null)
        {
            _lblBody.Text = t;
            _lblBody.ForeColor = Theme.Text;
        }
    }

    public string BodyText => _bodyText;

    /// <summary>点确定/应用时抓下来的参数（窗口关闭后仍可用）</summary>
    public ToolpathSettings? LastSettings { get; private set; }

    /// <summary>收集参数（几何由调用方另外提供）</summary>
    public ToolpathSettings GetSettings()
    {
        string processType = SelectedProcessType;
        string zText = _txtZValues.Text?.Trim() ?? "0";
        if (processType == "焊接")
        {
            List<double> zs = ParseZList(zText);
            zText = zs.Count > 0 ? zs[0].ToString("0.###", CultureInfo.InvariantCulture) : "0";
        }
        else if (IsAbsoluteZMode)
        {
            // 绝对模式只切一层（用户 2027-01-01 明确）：Z 列表里取最高的那个值作为刀路 Z；
            // 多层请用增量模式（起始 Z + 每层深度 + 层数）。
            // 这里不再把列表当多层，避免出现两条刀路。
            List<double> zs = ParseZList(zText);
            if (zs.Count > 0)
            {
                double one = zs.OrderByDescending(z => z).First();
                zText = one.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }

        return new ToolpathSettings
        {
            OperationName = string.IsNullOrWhiteSpace(_txtName.Text) ? "TRT_OP" : _txtName.Text.Trim(),
            OperationType = _cmbType.SelectedItem?.ToString() ?? "平面铣",
            ProcessType = processType,
            ToolName = SelectedToolName,
            BodyName = _bodyText,
            FaceNames = $"{_cutSets.Count} 个集",
            CutPattern = _cmbPattern.SelectedItem?.ToString() ?? "跟随部件",
            StepoverType = _cmbStepType.SelectedItem?.ToString() ?? "恒定",
            Stepover = ParseDecInRange(_txtStep.Text, 10m, 0.01m, 10000m),
            // 径向分层（附加刀路）：只有「平面铣 / 全功能加工」+「轮廓」模式才生效，其它一律 0 道
            RadialPassCount = RadialApplicable()
                ? (int)ParseDecInRange(_txtRadialPasses?.Text ?? "0", 0m, 0m, 64m)
                : 0,
            RadialStep = ParseDecInRange(_txtRadialStep?.Text ?? "10", 10m, 0.01m, 10000m),
            RadialDirection = _cmbRadialDir?.SelectedItem?.ToString() ?? "左",
            CutDepthType = _cmbDepthType.SelectedItem?.ToString() ?? "恒定",
            DepthPerCut = ParseDecInRange(_txtDepth.Text, 1m, 0.01m, 1000m),
            MinDepth = ParseDecInRange(_txtMinDepth.Text, 0m, 0m, 1000m),
            TopDistance = ParseDecInRange(_txtTopDist.Text, 0m, 0m, 1000m),
            FloorDistance = ParseDecInRange(_txtFloorDist.Text, 0m, 0m, 1000m),
            ZMode = processType == "焊接" ? "绝对" : (_cmbZMode.SelectedItem?.ToString() ?? "绝对"),
            ZValues = zText,
            Z0 = ParseDecInRange(_txtZ0.Text, 0m, -10000m, 10000m),
            ZTerm = (_txtZTerm?.Text ?? "").Trim(),
            ZStep = ParseDecInRange(_txtZStep.Text, 1m, 0.001m, 1000m),
            ZCount = (int)ParseDecInRange(_txtZCount.Text, 1m, 1m, 1000m),
            // v3 NX 风格进退刀（旧 ClosedEntry/OpenEntry/旧参数不再由界面赋值，保留 ToolpathSettings 默认值供旧属性 v2 兼容）
            EngageClosed = _cmbClosedEntry?.SelectedItem?.ToString() ?? "螺旋",
            EngageOpen = _cmbOpenEntry?.SelectedItem?.ToString() ?? "圆弧",
            ToolSide = _cmbToolSide?.SelectedItem?.ToString() ?? "开",
            EngageHelixDiameter = ParseDecInRange(_txtEngageHelixDiameter?.Text, 90m, 0.01m, 10000m),
            EngageHelixDiameterUnit = UnitToAttr(_cmbEngageHelixDiameterUnit),
            EngageRampAngle = ParseDecInRange(_txtEngageRampAngle?.Text, 15m, 0.01m, 89.99m),
            EngageHeight = ParseDecInRange(_txtEngageHeight?.Text, 3m, 0m, 10000m),
            EngageHeightFrom = _cmbEngageHeightFrom?.SelectedItem?.ToString() ?? "前一层",
            EngageArcRadius = ParseDecInRange(_txtEngageArcRadius?.Text, 50m, 0.01m, 10000m),
            EngageArcRadiusUnit = UnitToAttr(_cmbEngageArcRadiusUnit),
            EngageArcAngle = ParseDecInRange(_txtEngageArcAngle?.Text, 90m, 0.01m, 180m),
            EngageLeadLength = ParseDecInRange(_txtEngageLeadLength?.Text, 5m, 0.01m, 10000m),
            EngageLeadLengthUnit = UnitToAttr(_cmbEngageLeadLengthUnit),
            RetractType = _cmbRetractType?.SelectedItem?.ToString() ?? "与进刀相同",
            RetractFinalType = _cmbRetractFinalType?.SelectedItem?.ToString() ?? "与退刀相同",
            RetractLength = ParseDecInRange(_txtRetractLength?.Text, 5m, 0.01m, 10000m),
            RetractLengthUnit = UnitToAttr(_cmbRetractLengthUnit),
            RetractArcRadius = ParseDecInRange(_txtRetractArcRadius?.Text, 50m, 0.01m, 10000m),
            RetractArcRadiusUnit = UnitToAttr(_cmbRetractArcRadiusUnit),
            RetractArcAngle = ParseDecInRange(_txtRetractArcAngle?.Text, 90m, 0.01m, 180m),
            // 安全高度 / 进给：空/非法回退默认值；超范围夹到合法区间（不抛异常）
            SafeClearance = ParseDecInRange(_txtSafeClearance?.Text, 10m, 0.01m, 10000m),
            PlungeFeed = ParseDecInRange(_txtPlungeFeed?.Text, 0m, 0m, 1000000m),
            LeadFeed = ParseDecInRange(_txtLeadFeed?.Text, 0m, 0m, 1000000m),
            SpindleRpm = ParseDec(_txtRpm.Text, 3000),
            FeedRate = ParseDec(_txtFeed.Text, 1000)
        };
    }

    /// <summary>
    /// 编辑模式专用：只取「非切削移动」页的参数（改已有原生工序时用，
    /// 其它页的切削参数不在本次范围内）。
    /// </summary>
    public ToolpathSettings GetNonCuttingSettings() => new ToolpathSettings
    {
        EngageClosed = _cmbClosedEntry?.SelectedItem?.ToString() ?? "螺旋",
        EngageOpen = _cmbOpenEntry?.SelectedItem?.ToString() ?? "圆弧",
        EngageHelixDiameter = ParseDecInRange(_txtEngageHelixDiameter?.Text, 90m, 0.01m, 10000m),
        EngageHelixDiameterUnit = UnitToAttr(_cmbEngageHelixDiameterUnit),
        EngageRampAngle = ParseDecInRange(_txtEngageRampAngle?.Text, 15m, 0.01m, 89.99m),
        EngageHeight = ParseDecInRange(_txtEngageHeight?.Text, 3m, 0m, 10000m),
        EngageHeightFrom = _cmbEngageHeightFrom?.SelectedItem?.ToString() ?? "前一层",
        EngageArcRadius = ParseDecInRange(_txtEngageArcRadius?.Text, 50m, 0.01m, 10000m),
        EngageArcRadiusUnit = UnitToAttr(_cmbEngageArcRadiusUnit),
        EngageArcAngle = ParseDecInRange(_txtEngageArcAngle?.Text, 90m, 0.01m, 180m),
        EngageLeadLength = ParseDecInRange(_txtEngageLeadLength?.Text, 5m, 0.01m, 10000m),
        EngageLeadLengthUnit = UnitToAttr(_cmbEngageLeadLengthUnit),
        RetractType = _cmbRetractType?.SelectedItem?.ToString() ?? "与进刀相同",
        RetractFinalType = _cmbRetractFinalType?.SelectedItem?.ToString() ?? "与退刀相同",
        RetractLength = ParseDecInRange(_txtRetractLength?.Text, 5m, 0.01m, 10000m),
        RetractLengthUnit = UnitToAttr(_cmbRetractLengthUnit),
        RetractArcRadius = ParseDecInRange(_txtRetractArcRadius?.Text, 50m, 0.01m, 10000m),
        RetractArcRadiusUnit = UnitToAttr(_cmbRetractArcRadiusUnit),
        RetractArcAngle = ParseDecInRange(_txtRetractArcAngle?.Text, 90m, 0.01m, 180m),
        SafeClearance = ParseDecInRange(_txtSafeClearance?.Text, 10m, 0.01m, 10000m)
    };

    /// <summary>编辑模式：把读回的原生非切削参数填进控件</summary>
    internal void LoadNonCutting(NativeNonCutting.Values v)
    {
        if (v == null) return;
        Select(_cmbClosedEntry, v.ClosedType);
        Select(_cmbOpenEntry, v.OpenType);
        Select(_cmbRetractType, v.RetractType);
        Select(_cmbRetractFinalType, v.FinalRetractType);
        Select(_cmbEngageHeightFrom, v.HeightFrom);
        Select(_cmbEngageHelixDiameterUnit, v.HelixDiameterUnit);
        Select(_cmbEngageArcRadiusUnit, v.ArcRadiusUnit);
        Select(_cmbEngageLeadLengthUnit, v.LeadLengthUnit);
        Select(_cmbRetractLengthUnit, v.RetractLengthUnit);
        Select(_cmbRetractArcRadiusUnit, v.RetractArcRadiusUnit);
        _txtEngageHelixDiameter.Text = Fmt(v.HelixDiameter);
        _txtEngageRampAngle.Text = Fmt(v.RampAngle);
        _txtEngageHeight.Text = Fmt(v.Height);
        _txtEngageArcRadius.Text = Fmt(v.ArcRadius);
        _txtEngageArcAngle.Text = Fmt(v.ArcAngle);
        _txtEngageLeadLength.Text = Fmt(v.LeadLength);
        _txtRetractLength.Text = Fmt(v.RetractLength);
        _txtRetractArcRadius.Text = Fmt(v.RetractArcRadius);
        _txtRetractArcAngle.Text = Fmt(v.RetractArcAngle);
        _txtSafeClearance.Text = Fmt(v.SafeClearance);
        UpdateNonCuttingEnabled();
    }

    private static void Select(ComboBox? cb, string text)
    {
        if (cb == null) return;
        int i = cb.Items.IndexOf(text);
        if (i >= 0) cb.SelectedIndex = i;
    }

    private static string Fmt(double v) =>
        v.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>刀具切换时回填转速/进给（由调用方按刀具库查好后调用）</summary>
    public void ApplyToolParams(decimal? rpm, decimal? feed, decimal? depth)
    {
        if (rpm.HasValue) _txtRpm.Text = ((int)rpm.Value).ToString();
        if (feed.HasValue) _txtFeed.Text = ((int)feed.Value).ToString();
        if (depth.HasValue)
        {
            decimal d = Math.Min(1000m, Math.Max(0.01m, depth.Value));
            _txtDepth.Text = d.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
