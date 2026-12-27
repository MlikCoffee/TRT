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

    private TextBox _txtName = null!;
    private ComboBox _cmbType = null!, _cmbTool = null!, _cmbPattern = null!, _cmbStepType = null!;
    private ComboBox _cmbDepthType = null!;
    private ComboBox _cmbProcessType = null!;
    private NumericUpDown _numStep = null!, _numDepth = null!;
    private NumericUpDown _numMinDepth = null!, _numTopDist = null!, _numFloorDist = null!;
    private Label _lblDepthType = null!, _lblDepth = null!, _lblMinDepth = null!, _lblTopDist = null!, _lblFloorDist = null!, _lblCutTip = null!;

    // 用户定义铣（B 新工序）自己的深度/切削层字段
    private Panel _cutNxGroup = null!, _cutUserPanel = null!;
    private ComboBox _cmbZMode = null!;
    private TextBox _txtZValues = null!;
    private Button _btnPickZ = null!;
    private NumericUpDown _numZ0 = null!, _numZStep = null!, _numZCount = null!;
    private Label _lblZMode = null!, _lblZValues = null!, _lblZ0 = null!, _lblZStep = null!, _lblZCount = null!, _lblZTip = null!, _lblZPick = null!;

    // 进给率和速度页：全部用纯文本框（不用 NumericUpDown，避免右边的上下箭头/灰块）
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
    private Label _lblBoundary = null!, _lblFloor = null!;
    private Panel? _geoPage;
    private string _mcsText = "";
    private string _blankText = "", _checkText = "";
    private bool _bodyLocked;   // 已有 WORKPIECE 部件：只读，不显示「选择」
    private string _boundaryText = "", _floorText = "";
    private NXOpen.Tag[] _boundaryTags = Array.Empty<NXOpen.Tag>();
    private NXOpen.Tag _floorTag;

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

    /// <summary>请求在 NX 里选择底面（面）</summary>
    public event EventHandler? FloorSelectRequested;

    /// <summary>请求在 NX「点」对话框里选模型点（取 MCS 下的 Z）</summary>
    public event EventHandler? PointsPickRequested;

    /// <summary>点了「应用」（不关窗口，只创建）</summary>
    public event EventHandler? ApplyRequested;

    public OperationWindow()
    {
        Text = "创建工序";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(980, 720);
        MinimumSize = new Size(820, 600);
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
            Text = "提示：几何体页会读取 WORKPIECE 的部件/毛坯/检查体；3D 切削区域可选多个集"
        };

        Controls.Add(_host);
        Controls.Add(_nav);
        Controls.Add(_hint);
        Controls.Add(bottom);

        BuildPages();

        btnOk.Click += (_, _) =>
        {
            LastSettings = GetSettings();     // 先取值：Close() 之后控件就销毁了
            LastCutSets = new List<NXOpen.Tag[]>(_cutSets);
            LastBlankTag = _blankTag;
            LastCheckTag = _checkTag;
            LastBoundaryTags = _boundaryTags;
            LastFloorTag = _floorTag;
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
            ApplyRequested?.Invoke(this, EventArgs.Empty);
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        _nav.SelectedIndex = 0;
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
        _pages["非切削移动"] = BuildTipPage("非切削移动", "进刀/退刀/转移/避让，后续版本接入。");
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
        _cmbType.Items.AddRange(new object[] { "平面铣", "型腔铣", "等高轮廓铣", "用户定义铣" });
        _cmbType.SelectedIndex = 0;
        // 工序类型变了 → 几何体页跟着变（平面铣：边界+底面；型腔/等高：切削区域）
        // 平面铣用开放边界，默认必须「轮廓」；跟随部件/跟随周边会生成空刀轨。
        _cmbType.SelectedIndexChanged += (_, _) =>
        {
            if (_cmbPattern != null)
                _cmbPattern.SelectedIndex = SelectedOperationType == "平面铣" ? 2 : 0;
            RebuildGeometryPage();
            UpdateCutLevelPage();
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
        _cmbPattern.Items.AddRange(new object[] { "跟随部件", "跟随周边", "轮廓" });
        _cmbPattern.SelectedIndex = 2;   // 平面铣默认轮廓（开放边界不能用跟随部件）
        g2.Controls.Add(RowLabel("切削模式", 12, y));
        g2.Controls.Add(_cmbPattern);
        y += 42;

        _cmbStepType = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbStepType.Items.AddRange(new object[] { "恒定", "刀具百分比", "残余高度" });
        _cmbStepType.SelectedIndex = 0;
        g2.Controls.Add(RowLabel("步距模式", 12, y));
        g2.Controls.Add(_cmbStepType);
        y += 42;

        _numStep = new NumericUpDown { Location = new Point(430, y), Size = new Size(300, 28), DecimalPlaces = 2, Maximum = 10000, Minimum = 0.01m, Value = 70, TextAlign = HorizontalAlignment.Right };
        g2.Controls.Add(RowLabel("步距 mm", 12, y));
        g2.Controls.Add(_numStep);

        page.Controls.Add(g1);
        page.Controls.Add(g2);
        return page;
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

        _numDepth = new NumericUpDown { Location = new Point(430, y), Size = new Size(300, 28), DecimalPlaces = 2, Maximum = 1000, Minimum = 0.01m, Value = 1, TextAlign = HorizontalAlignment.Right };
        _lblDepth = RowLabel("每刀深度 mm", 12, y);
        g.Controls.Add(_lblDepth);
        g.Controls.Add(_numDepth);
        y += 46;

        _numMinDepth = new NumericUpDown { Location = new Point(430, y), Size = new Size(300, 28), DecimalPlaces = 2, Maximum = 1000, Minimum = 0, Value = 0, TextAlign = HorizontalAlignment.Right };
        _lblMinDepth = RowLabel("最小深度 mm", 12, y);
        g.Controls.Add(_lblMinDepth);
        g.Controls.Add(_numMinDepth);
        y += 46;

        _numTopDist = new NumericUpDown { Location = new Point(430, y), Size = new Size(300, 28), DecimalPlaces = 2, Maximum = 1000, Minimum = 0, Value = 0, TextAlign = HorizontalAlignment.Right };
        _lblTopDist = RowLabel("离顶面距离 mm", 12, y);
        g.Controls.Add(_lblTopDist);
        g.Controls.Add(_numTopDist);
        y += 46;

        _numFloorDist = new NumericUpDown { Location = new Point(430, y), Size = new Size(300, 28), DecimalPlaces = 2, Maximum = 1000, Minimum = 0, Value = 0, TextAlign = HorizontalAlignment.Right };
        _lblFloorDist = RowLabel("离底面距离 mm", 12, y);
        g.Controls.Add(_lblFloorDist);
        g.Controls.Add(_numFloorDist);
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

        // ---- 用户定义铣（B 新工序）自己的切削层 ----
        _cutUserPanel = new Panel { Location = new Point(0, 0), Size = new Size(760, 520), BackColor = Color.White, Visible = false };
        var gu = Group("切削层（用户定义铣 / B 新工序）", 0, 0, 760, 520, out int tu);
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

        _numZ0 = new NumericUpDown { Location = new Point(430, yu), Size = new Size(190, 28), DecimalPlaces = 3, Maximum = 10000, Minimum = -10000, Value = 0, TextAlign = HorizontalAlignment.Right };
        _lblZ0 = RowLabel("起始 Z mm", 12, yu);
        gu.Controls.Add(_lblZ0);
        gu.Controls.Add(_numZ0);
        yu += 46;

        _numZStep = new NumericUpDown { Location = new Point(430, yu), Size = new Size(300, 28), DecimalPlaces = 3, Maximum = 1000, Minimum = 0.001m, Value = 1, TextAlign = HorizontalAlignment.Right };
        _lblZStep = RowLabel("每层深度 mm", 12, yu);
        gu.Controls.Add(_lblZStep);
        gu.Controls.Add(_numZStep);
        yu += 46;

        _numZCount = new NumericUpDown { Location = new Point(430, yu), Size = new Size(300, 28), DecimalPlaces = 0, Maximum = 1000, Minimum = 1, Value = 1, TextAlign = HorizontalAlignment.Right };
        _lblZCount = RowLabel("层数", 12, yu);
        gu.Controls.Add(_lblZCount);
        gu.Controls.Add(_numZCount);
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

    /// <summary>用户定义铣切削层：绝对=Z 列表；增量=起始 Z + 每层深度 + 层数。</summary>
    private void UpdateUserZFields()
    {
        if (_cmbZMode == null || _lblZTip == null || _lblZMode == null) return;
        bool welding = SelectedProcessType == "焊接";
        bool abs = welding || _cmbZMode.SelectedIndex <= 0;

        _lblZMode.Visible = _cmbZMode.Visible = !welding;
        _lblZValues.Text = welding ? "Z mm（焊接单层）" : "Z 列表 mm（逗号分隔）";
        _lblZValues.Visible = _txtZValues.Visible = welding || abs;
        _btnPickZ.Visible = true;
        _btnPickZ.Location = new Point(630, (welding || abs) ? _txtZValues.Top : _numZ0.Top);
        _lblZ0.Visible = _numZ0.Visible = !abs;
        _lblZStep.Visible = _numZStep.Visible = !abs;
        _lblZCount.Visible = _numZCount.Visible = !abs;

        if (welding)
        {
            _lblZTip.Location = new Point(12, 130);
            _lblZTip.Text = "B 新工序（用户定义铣）切削层 · 焊接（FSW）：\r\n" +
                "  · 焊接只有一层刀路，Z 只取一个值（相对 MCS，mm）；\r\n" +
                "  · 可手输，或点「选模型点」从模型取该点 Z（再取会替换）；\r\n" +
                "  · 现有试验线会在这一个 Z 上画一遍；层间下刀暂不接。";
            _lblZPick.Location = new Point(12, 330);
        }
        else
        {
            _lblZTip.Location = new Point(12, abs ? 130 : 268);
            _lblZTip.Text = "B 新工序（用户定义铣）切削层：\r\n" +
                "  · 绝对：填 Z 列表（相对 MCS，mm）；点「选模型点」取一个点的 Z 加入，多层就再点一次；\r\n" +
                "  · 增量：起始 Z + 每层深度 + 层数；点「选模型点」取该点 Z 作为起始 Z；\r\n" +
                "  · 现有试验线按每层 Z 各画一遍（层间下刀暂不接）；后续再接选边曲线 / 搅拌头联动。";
            _lblZPick.Location = new Point(12, abs ? 330 : 430);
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
            if (d < _numZ0.Minimum) d = _numZ0.Minimum;
            if (d > _numZ0.Maximum) d = _numZ0.Maximum;
            _numZ0.Value = d;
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
    ///   用户定义铣    → 不适用（UDOP 自己处理深度）
    /// </summary>
    private void UpdateCutLevelPage()
    {
        if (_cmbDepthType == null || _lblCutTip == null) return;

        string opType = SelectedOperationType;
        bool isPlanar = opType == "平面铣";
        bool is3D = opType == "型腔铣" || opType == "等高轮廓铣";
        bool isUser = opType == "用户定义铣";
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
        _lblDepth.Visible = _numDepth.Visible = showMain;
        _lblDepth.Text = isPlanar ? "公共每刀深度 mm" : "每刀深度 mm";
        _lblMinDepth.Visible = _numMinDepth.Visible = isPlanar;
        _lblTopDist.Visible = _numTopDist.Visible = isPlanar;
        _lblFloorDist.Visible = _numFloorDist.Visible = isPlanar;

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
    /// 按当前「工序类型」重建几何体页。
    ///   · 平面铣        → 部件、边界（曲线/边）、底面（面）、毛坯、检查体
    ///   · 型腔铣/等高       → 部件、毛坯、检查体、切削区域（集列表）
    ///   · 用户定义铣       → MCS、部件、毛坯、检查体（不显示切削区域）
    /// </summary>
    private void RebuildGeometryPage()
    {
        if (_geoPage == null) return;

        string opType = SelectedOperationType;
        bool isPlanar = opType == "平面铣";
        bool is3D = opType == "型腔铣" || opType == "等高轮廓铣";

        _geoPage.SuspendLayout();
        _geoPage.Controls.Clear();

        _lblMcs = null!;
        _lblBody = null!;
        _lblBlank = null!;
        _lblCheck = null!;
        _lblBoundary = null!;
        _lblFloor = null!;
        _gridSets = null!;

        var g = Group(isPlanar ? "几何体（平面铣）" : "几何体", 0, 0, 760, 520, out int t);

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
            // ---- 切削区域（集列表）----
            g.Controls.Add(RowLabel("切削区域", 12, y));

            _gridSets = new DataGridView
            {
                Location = new Point(150, y),
                Size = new Size(430, 130),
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
            tipText = "用户定义铣：\r\n" +
                      "  MCS：只读（读取 WORKPIECE 上级的 MCS）\r\n" +
                      partLine +
                      "  毛坯：沿用 WORKPIECE 已有毛坯；都没有才自动块（四周 5mm）\r\n" +
                      "  检查体：避让几何，可不选\r\n" +
                      "  用户定义铣不显示切削区域";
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
        _geoPage.ResumeLayout();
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

    /// <summary>边界（平面铣）—— 窗口关闭后仍可用</summary>
    public NXOpen.Tag[] LastBoundaryTags { get; private set; } = Array.Empty<NXOpen.Tag>();

    /// <summary>底面（平面铣）—— Tag</summary>
    public NXOpen.Tag LastFloorTag { get; private set; }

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
                   "  · 焊接（FSW）：只有一层刀路，用户定义铣的切削层只取一个 Z；\r\n" +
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
            Stepover = _numStep.Value,
            CutDepthType = _cmbDepthType.SelectedItem?.ToString() ?? "恒定",
            DepthPerCut = _numDepth.Value,
            MinDepth = _numMinDepth.Value,
            TopDistance = _numTopDist.Value,
            FloorDistance = _numFloorDist.Value,
            ZMode = processType == "焊接" ? "绝对" : (_cmbZMode.SelectedItem?.ToString() ?? "绝对"),
            ZValues = zText,
            Z0 = _numZ0.Value,
            ZStep = _numZStep.Value,
            ZCount = (int)_numZCount.Value,
            SpindleRpm = ParseDec(_txtRpm.Text, 3000),
            FeedRate = ParseDec(_txtFeed.Text, 1000)
        };
    }

    /// <summary>刀具切换时回填转速/进给（由调用方按刀具库查好后调用）</summary>
    public void ApplyToolParams(decimal? rpm, decimal? feed, decimal? depth)
    {
        if (rpm.HasValue) _txtRpm.Text = ((int)rpm.Value).ToString();
        if (feed.HasValue) _txtFeed.Text = ((int)feed.Value).ToString();
        if (depth.HasValue) _numDepth.Value = Math.Min(_numDepth.Maximum, Math.Max(_numDepth.Minimum, depth.Value));
    }
}
