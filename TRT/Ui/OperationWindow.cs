using System;
using System.Collections.Generic;
using System.Drawing;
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
    private NumericUpDown _numStep = null!, _numDepth = null!, _numRpm = null!, _numFeed = null!;
    private Label _lblBody = null!;
    private DataGridView _gridSets = null!;
    private Label _lblBlank = null!, _lblCheck = null!;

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
            Text = "提示：几何体页可以分别选择「部件」和「切削面积」"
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
            DialogResult = DialogResult.OK;
            Close();
        };
        btnApply.Click += (_, _) =>
        {
            LastSettings = GetSettings();
            LastCutSets = new List<NXOpen.Tag[]>(_cutSets);
            LastBlankTag = _blankTag;
            LastCheckTag = _checkTag;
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
        _pages["切削层"] = BuildTipPage("切削层", "切削深度、每刀深度等参数在「主要」页设置。");
        _pages["策略"] = BuildTipPage("策略", "陡峭/非陡峭策略、合并距离等，后续版本接入。");
        _pages["非切削移动"] = BuildTipPage("非切削移动", "进刀/退刀/转移/避让，后续版本接入。");
        _pages["选项"] = BuildTipPage("选项", "工序名称、程序组、方法组等。");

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
        _cmbType.Items.AddRange(new object[] { "平面铣", "型腔铣", "等高轮廓铣" });
        _cmbType.SelectedIndex = 0;
        g1.Controls.Add(RowLabel("工序名称", 12, t1));
        g1.Controls.Add(RowLabel("工序类型", 12, t1 + 38));
        g1.Controls.Add(_txtName);
        g1.Controls.Add(_cmbType);

        // 刀轨设置
        var g2 = Group("刀轨设置", 0, 128, 760, 268, out int t2);
        int y = t2;
        _cmbTool = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        g2.Controls.Add(RowLabel("刀具", 12, y));
        g2.Controls.Add(_cmbTool);
        y += 42;

        _cmbPattern = new ComboBox { Location = new Point(430, y), Size = new Size(300, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbPattern.Items.AddRange(new object[] { "跟随部件", "跟随周边", "轮廓" });
        _cmbPattern.SelectedIndex = 0;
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
        y += 42;

        _numDepth = new NumericUpDown { Location = new Point(430, y), Size = new Size(300, 28), DecimalPlaces = 2, Maximum = 1000, Minimum = 0.01m, Value = 1, TextAlign = HorizontalAlignment.Right };
        g2.Controls.Add(RowLabel("每刀深度 mm", 12, y));
        g2.Controls.Add(_numDepth);

        page.Controls.Add(g1);
        page.Controls.Add(g2);
        return page;
    }

    private Panel BuildGeometryPage()
    {
        var page = new Panel { BackColor = Theme.WindowBg };

        var g = Group("几何体", 0, 0, 760, 470, out int t);

        // ---- 部件 ----
        _lblBody = MakeSlot(t);
        var b1 = MakePickButton(t, "选择");
        b1.Click += (_, _) => BodySelectRequested?.Invoke(this, EventArgs.Empty);
        g.Controls.Add(RowLabel("部件", 12, t));
        g.Controls.Add(_lblBody);
        g.Controls.Add(b1);

        // ---- 毛坯 ----
        int y = t + 46;
        _lblBlank = MakeSlot(y);
        var b2 = MakePickButton(y, "选择");
        b2.Click += (_, _) => BlankSelectRequested?.Invoke(this, EventArgs.Empty);
        g.Controls.Add(RowLabel("毛坯", 12, y));
        g.Controls.Add(_lblBlank);
        g.Controls.Add(b2);

        // ---- 检查体 ----
        y += 46;
        _lblCheck = MakeSlot(y);
        var b3 = MakePickButton(y, "选择");
        b3.Click += (_, _) => CheckSelectRequested?.Invoke(this, EventArgs.Empty);
        g.Controls.Add(RowLabel("检查体", 12, y));
        g.Controls.Add(_lblCheck);
        g.Controls.Add(b3);

        // ---- 切削面积（集列表）----
        y += 56;
        g.Controls.Add(RowLabel("切削面积", 12, y));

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

        var btnAdd = new Button { Text = "添加集", Location = new Point(590, y), Size = new Size(80, 30), UseVisualStyleBackColor = true };
        btnAdd.Click += (_, _) => FacesSelectRequested?.Invoke(this, EventArgs.Empty);

        var btnDel = new Button { Text = "删除集", Location = new Point(590, y + 36), Size = new Size(80, 30), UseVisualStyleBackColor = true };
        btnDel.Click += (_, _) => RemoveSelectedSet();

        g.Controls.Add(btnAdd);
        g.Controls.Add(btnDel);

        var tip = new Label
        {
            Text = "部件：只能选实体，赋给 WORKPIECE\r\n" +
                   "毛坯：不选则自动块（四周 5mm）\r\n" +
                   "检查体：避让几何，可不选\r\n" +
                   "切削面积：每个「集」是一组面",
            AutoSize = true,
            Location = new Point(12, y + 140),
            ForeColor = Theme.TextMuted
        };
        g.Controls.Add(tip);

        page.Controls.Add(g);
        return page;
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

    /// <summary>回填毛坯</summary>
    public void SetBlank(NXOpen.Tag tag, string text)
    {
        _blankTag = tag;
        _lblBlank.Text = text;
        _lblBlank.ForeColor = Theme.Text;
    }

    /// <summary>回填检查体</summary>
    public void SetCheck(NXOpen.Tag tag, string text)
    {
        _checkTag = tag;
        _lblCheck.Text = text;
        _lblCheck.ForeColor = Theme.Text;
    }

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

        var g = Group("进给率和速度", 0, 0, 760, 200, out int t);

        _numRpm = new NumericUpDown { Location = new Point(430, t), Size = new Size(300, 28), Maximum = 60000, Minimum = 0, Value = 3000, TextAlign = HorizontalAlignment.Right };
        _numFeed = new NumericUpDown { Location = new Point(430, t + 42), Size = new Size(300, 28), Maximum = 60000, Minimum = 0, Value = 1000, TextAlign = HorizontalAlignment.Right };

        g.Controls.Add(RowLabel("主轴转速 rpm", 12, t));
        g.Controls.Add(_numRpm);
        g.Controls.Add(RowLabel("切削进给 mm/min", 12, t + 42));
        g.Controls.Add(_numFeed);

        var tip = new Label
        {
            Text = "选择刀具后会自动填入刀具库里的转速/进给（刀具库没填则保持当前值）",
            AutoSize = true,
            Location = new Point(12, t + 92),
            ForeColor = Theme.TextMuted
        };
        g.Controls.Add(tip);

        page.Controls.Add(g);
        return page;
    }

    private Panel BuildTipPage(string title, string text)
    {
        var page = new Panel { BackColor = Theme.WindowBg };
        var g = Group(title, 0, 0, 760, 120, out int t);
        g.Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(12, t), ForeColor = Theme.TextMuted });
        page.Controls.Add(g);
        return page;
    }

    // ==================================================================
    // 外部接口
    // ==================================================================
    public void SetTools(IEnumerable<string> names)
    {
        _cmbTool.Items.Clear();
        foreach (string n in names) _cmbTool.Items.Add(n);
        if (_cmbTool.Items.Count > 0) _cmbTool.SelectedIndex = 0;
    }

    public string SelectedToolName => _cmbTool.SelectedItem?.ToString() ?? "";

    public void SetBodyText(string t)
    {
        _bodyText = t;
        _lblBody.Text = t;
        _lblBody.ForeColor = t == "未选择" ? Theme.TextMuted : Theme.Text;
    }

    public string BodyText => _bodyText;

    /// <summary>点确定/应用时抓下来的参数（窗口关闭后仍可用）</summary>
    public ToolpathSettings? LastSettings { get; private set; }

    /// <summary>收集参数（几何由调用方另外提供）</summary>
    public ToolpathSettings GetSettings()
    {
        return new ToolpathSettings
        {
            OperationName = string.IsNullOrWhiteSpace(_txtName.Text) ? "TRT_OP" : _txtName.Text.Trim(),
            OperationType = _cmbType.SelectedItem?.ToString() ?? "平面铣",
            ToolName = SelectedToolName,
            BodyName = _bodyText,
            FaceNames = $"{_cutSets.Count} 个集",
            CutPattern = _cmbPattern.SelectedItem?.ToString() ?? "跟随部件",
            StepoverType = _cmbStepType.SelectedItem?.ToString() ?? "恒定",
            Stepover = _numStep.Value,
            DepthPerCut = _numDepth.Value,
            SpindleRpm = _numRpm.Value,
            FeedRate = _numFeed.Value
        };
    }

    /// <summary>刀具切换时回填转速/进给（由调用方按刀具库查好后调用）</summary>
    public void ApplyToolParams(decimal? rpm, decimal? feed, decimal? depth)
    {
        if (rpm.HasValue) _numRpm.Value = Math.Min(_numRpm.Maximum, Math.Max(_numRpm.Minimum, rpm.Value));
        if (feed.HasValue) _numFeed.Value = Math.Min(_numFeed.Maximum, Math.Max(_numFeed.Minimum, feed.Value));
        if (depth.HasValue) _numDepth.Value = Math.Min(_numDepth.Maximum, Math.Max(_numDepth.Minimum, depth.Value));
    }
}
