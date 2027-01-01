using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace TRT;

/// <summary>刀路参数</summary>
public sealed class ToolpathSettings
{
      public string OperationName = "TRT_OP";
      public string OperationType = "平面铣";
      /// <summary>加工类型：铣削 / 增材 / 焊接；焊接（FSW）只有一层刀路</summary>
      public string ProcessType = "铣削";
      public string ToolName = "";
    public string BodyName = "";
    public string FaceNames = "";

    /// <summary>切削模式（跟随部件 / 跟随周边 / 轮廓 / 往复 / 单向 / 摆线 / 同心往复）</summary>
    public string CutPattern = "跟随部件";

    /// <summary>
    /// 选边/轨迹线的刀具侧（NX 平面铣语义）：开=刀具中心压线（无偏置）、左侧=刀具在线的左侧（相切）、右侧=刀具在线的右侧（相切）。
    /// 仅「平面铣」（部件边界）与「全功能加工」（轨迹边）使用；型腔铣/等高不显示。
    /// </summary>
    public string ToolSide = "开";

    /// <summary>步距模式（恒定 / 刀具百分比 / 残余高度）；默认刀具百分比（用户 2027-01-01 定）</summary>
    public string StepoverType = "刀具百分比";

    // ---- 径向分层（附加刀路）----
    /// <summary>附加刀路数（径向分层的道次数）；0 = 不启用。仅「平面铣 / 全功能加工」+「轮廓」模式生效。</summary>
    public int RadialPassCount = 0;
    /// <summary>径向步距（mm）。全功能加工用这个；平面铣的径向间距取「刀轨设置」里的步距（NX 原生语义）。</summary>
    public decimal RadialStep = 10m;
    /// <summary>径向偏置方向：左 / 右（沿轨迹前进方向）。全功能加工用。</summary>
    public string RadialDirection = "左";

    /// <summary>切削深度模式（恒定 / 最优化 / 仅底面）</summary>
    public string CutDepthType = "恒定";

    /// <summary>是否「使底面余量与侧面余量一致」</summary>
    public bool FloorSameAsSide = false;

    public decimal Stepover = 10m;
    public decimal StockSide = 0.0m;
    public decimal StockFloor = 0.0m;
    public decimal DepthPerCut = 1.0m;

    /// <summary>平面铣「用户定义」切削深度：最小深度 / 离顶面距离 / 离底面距离（mm）</summary>
    public decimal MinDepth = 0.0m;
    public decimal TopDistance = 0.0m;
    public decimal FloorDistance = 0.0m;

    /// <summary>全功能加工（B 新工序）自己的切削层：绝对 Z 列表 / 增量 起始Z+每层深+层数</summary>
    public string ZMode = "绝对";     // 绝对 / 增量
    public string ZValues = "0";     // 绝对模式的 Z 列表（逗号分隔，相对 MCS）
    public decimal Z0 = 0.0m;
    /// <summary>全功能加工增量：Z 终止（留空=沿用旧「起始+每层深度+层数」逻辑；填了则自动按起始→终止分层）</summary>
    public string ZTerm = "";
    public decimal ZStep = 1.0m;
    public int ZCount = 1;
    /// <summary>全功能加工非切削移动：封闭进刀（螺旋 / 插削 / 沿形状斜进刀）</summary>
    public string ClosedEntry = "螺旋";
    /// <summary>全功能加工非切削移动：开放进刀（圆弧 / 线性）</summary>
    public string OpenEntry = "圆弧";
    public decimal FeedRate = 1000m;
    public decimal SpindleRpm = 3000m;

    // ---- 全功能加工非切削移动（v1.5）：进退刀参数 ----
    /// <summary>安全高度：最高切削层 Z + 该值（mm）</summary>
    public decimal SafeClearance = 10m;
    /// <summary>螺旋进刀半径（mm）</summary>
    public decimal HelixRadius = 5m;
    /// <summary>螺旋螺距（mm/圈）</summary>
    public decimal HelixPitch = 5m;
    /// <summary>斜进刀角度（度）</summary>
    public decimal RampAngleDeg = 30m;
    /// <summary>开放圆弧进刀半径（mm）</summary>
    public decimal ArcRadius = 5m;
    /// <summary>开放线性进刀长度（mm）</summary>
    public decimal LeadInLength = 5m;
    /// <summary>下刀进给（mm/min）；0 = 沿用 NX 工序进给</summary>
    public decimal PlungeFeed = 0m;
    /// <summary>切入进给（mm/min）；0 = 沿用 NX 工序进给</summary>
    public decimal LeadFeed = 0m;

    // ---- 全功能加工非切削移动（v3，NX 风格进退刀）：进刀 ----
    // 单位字段存属性值约定：刀具百分比 = "TOOL_PERCENT"，毫米 = "MM"（OpCreate 写属性时直接用）。
    /// <summary>封闭区域进刀类型：与开放区域相同 / 螺旋 / 沿形状斜进刀 / 插削 / 无</summary>
    public string EngageClosed = "螺旋";
    /// <summary>开放区域进刀类型：与封闭区域相同 / 线性 / 线性-相对于切削 / 圆弧 / 无</summary>
    public string EngageOpen = "圆弧";
    /// <summary>螺旋直径（单位见 EngageHelixDiameterUnit）</summary>
    public decimal EngageHelixDiameter = 90m;
    /// <summary>螺旋直径单位：TOOL_PERCENT / MM</summary>
    public string EngageHelixDiameterUnit = "TOOL_PERCENT";
    /// <summary>斜坡角（度），0 &lt; 角度 &lt; 90</summary>
    public decimal EngageRampAngle = 15m;
    /// <summary>进刀高度（mm），切削层上方开始进刀</summary>
    public decimal EngageHeight = 3m;
    /// <summary>高度起点：前一层 / 当前层</summary>
    public string EngageHeightFrom = "前一层";
    /// <summary>圆弧半径（单位见 EngageArcRadiusUnit）</summary>
    public decimal EngageArcRadius = 50m;
    /// <summary>圆弧半径单位：TOOL_PERCENT / MM</summary>
    public string EngageArcRadiusUnit = "TOOL_PERCENT";
    /// <summary>圆弧角度（度），0 &lt; 角度 &lt;= 180</summary>
    public decimal EngageArcAngle = 90m;
    /// <summary>开放线性长度（单位见 EngageLeadLengthUnit）</summary>
    public decimal EngageLeadLength = 5m;
    /// <summary>开放线性长度单位：MM / TOOL_PERCENT</summary>
    public string EngageLeadLengthUnit = "MM";

    // ---- 全功能加工非切削移动（v3，NX 风格进退刀）：退刀 ----
    /// <summary>退刀类型：与进刀相同 / 线性 / 圆弧 / 抬刀</summary>
    public string RetractType = "与进刀相同";
    /// <summary>最终退刀类型：与退刀相同 / 抬刀</summary>
    public string RetractFinalType = "与退刀相同";
    /// <summary>线性退刀长度（单位见 RetractLengthUnit）</summary>
    public decimal RetractLength = 5m;
    /// <summary>线性退刀长度单位：MM / TOOL_PERCENT</summary>
    public string RetractLengthUnit = "MM";
    /// <summary>圆弧退刀半径（单位见 RetractArcRadiusUnit）</summary>
    public decimal RetractArcRadius = 50m;
    /// <summary>圆弧退刀半径单位：TOOL_PERCENT / MM</summary>
    public string RetractArcRadiusUnit = "TOOL_PERCENT";
    /// <summary>圆弧退刀角度（度），0 &lt; 角度 &lt;= 180</summary>
    public decimal RetractArcAngle = 90m;

    public override string ToString()
    {
        return $"工序={OperationName}, 类型={OperationType}, 刀具={ToolName}, 实体={BodyName}, 面={FaceNames}, " +
               $"切削模式={CutPattern}, 步距模式={StepoverType}, 步距={Stepover}, " +
               $"侧余量={StockSide}, 底余量={StockFloor}, 每刀深={DepthPerCut}, " +
               $"进给={FeedRate}, 转速={SpindleRpm}, " +
               $"封闭进刀={ClosedEntry}, 开放进刀={OpenEntry}, " +
               $"安全高度={SafeClearance}, 螺旋半径={HelixRadius}, 螺旋螺距={HelixPitch}, 斜进刀角度={RampAngleDeg}, " +
               $"圆弧半径={ArcRadius}, 线性进刀长度={LeadInLength}, 下刀进给={PlungeFeed}, 切入进给={LeadFeed}; " +
               $"v3进刀: 封闭={EngageClosed}, 开放={EngageOpen}, 螺旋直径={EngageHelixDiameter}({EngageHelixDiameterUnit}), " +
               $"斜坡角={EngageRampAngle}, 高度={EngageHeight}, 高度起点={EngageHeightFrom}, " +
               $"圆弧半径={EngageArcRadius}({EngageArcRadiusUnit}), 圆弧角度={EngageArcAngle}, " +
               $"开放线性长度={EngageLeadLength}({EngageLeadLengthUnit}); " +
               $"v3退刀: 类型={RetractType}, 最终类型={RetractFinalType}, 线性长度={RetractLength}({RetractLengthUnit}), " +
               $"圆弧半径={RetractArcRadius}({RetractArcRadiusUnit}), 圆弧角度={RetractArcAngle}";
    }
}

/// <summary>
/// 刀路参数输入区。界面布局在 ToolpathPanel.Designer.cs 中，可用设计器编辑。
/// 几何体和加工面通过「选择」按钮在 NX 里交互拾取。
/// </summary>
public sealed partial class ToolpathPanel : UserControl
{
    /// <summary>请求在 NX 里选择几何体</summary>
    public event EventHandler? BodySelectRequested;

    /// <summary>请求在 NX 里选择加工面</summary>
    public event EventHandler? FacesSelectRequested;

    /// <summary>选中刀具并自动带出参数后触发（参数为刀具名）</summary>
    public event EventHandler<string>? ToolParamsApplied;

    /// <summary>刀具名 → 刀具库定义，用于选刀时自动带参数</summary>
    private readonly Dictionary<string, ToolDef> _toolDefs = new();

    public ToolpathPanel()
    {
        InitializeComponent();

        btnSelectBody.Click += (_, _) => BodySelectRequested?.Invoke(this, EventArgs.Empty);
        btnSelectFace.Click += (_, _) => FacesSelectRequested?.Invoke(this, EventArgs.Empty);

        // ★ 分隔线由「面板自己」绘制，不依赖 TableLayoutPanel 的 CellPaint：
        //   CellPaint 在透明背景下不触发，实测画不出来（踩过两次）。
        //   这里让表格透明，面板背景为白，在 OnPaint 里按行高算位置画线。
        BackColor = Color.White;
        tableLayout.BackColor = Color.Transparent;

        if (cmbType.Items.Count > 0) cmbType.SelectedIndex = 0;
        if (cmbCutPattern.Items.Count > 0) cmbCutPattern.SelectedIndex = 0;   // 跟随部件
        if (cmbStepoverType.Items.Count > 0) cmbStepoverType.SelectedIndex = 1; // 刀具百分比（默认，用户 2027-01-01 定）
        if (cmbCutDepthType.Items.Count > 0) cmbCutDepthType.SelectedIndex = 0; // 恒定

        // 余量联动：勾选后底面余量跟随侧壁余量
        // 选刀后自动带出刀具库里的转速/进给/每刀深度
        cmbTool.SelectedIndexChanged += (_, _) => ApplyToolParams();

        numStockFloor.Enabled = !chkFloorSameAsSide.Checked;
        chkFloorSameAsSide.CheckedChanged += (_, _) =>
        {
            numStockFloor.Enabled = !chkFloorSameAsSide.Checked;
            if (chkFloorSameAsSide.Checked) numStockFloor.Value = numStockSide.Value;
        };
        numStockSide.ValueChanged += (_, _) =>
        {
            if (chkFloorSameAsSide.Checked) numStockFloor.Value = numStockSide.Value;
        };
    }

    /// <summary>
    /// 分组分隔线绘制在中“行边界”上。
    /// 组划分（行号）：
    ///   0-2  基本信息（名称/类型/刀具）
    ///   3-4  几何（几何体/加工面）
    ///   5-7  刀轨（切削模式/步距模式/步距值）
    ///   8-10 余量（侧壁/底面/联动）
    ///   11-12 切削深度
    ///   13-14 进给与转速
    /// </summary>
    private static readonly int[] GroupSeparatorRows = [2, 3, 5, 8, 11, 13];

    /// <summary>按行高计算分隔线位置并在面板上绘制</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        int[] heights = tableLayout.GetRowHeights();
        if (heights.Length == 0) return;

        using var pen = new Pen(Theme.Border);      // #D6D6D6

        int y = tableLayout.Top;
        int next = 0;

        for (int row = 0; row < heights.Length; row++)
        {
            if (row > 0 && next < GroupSeparatorRows.Length && row == GroupSeparatorRows[next])
            {
                e.Graphics.DrawLine(pen,
                    tableLayout.Left + 4, y,
                    tableLayout.Right - 4, y);
                next++;
            }
            y += heights[row];
        }
    }

    // ---------------- 外部回填 ----------------
    /// <summary>
    /// 填充刀具下拉：先用刀具库定义（带工艺参数），再补充部件里已有的刀具名（无参数）。
    /// </summary>
    public void SetTools(IEnumerable<ToolDef> defs, IEnumerable<string> extraNames)
    {
        _toolDefs.Clear();
        cmbTool.Items.Clear();

        foreach (ToolDef d in defs)
        {
            if (string.IsNullOrWhiteSpace(d.Name)) continue;
            _toolDefs[d.Name] = d;
            cmbTool.Items.Add(d.Name);
        }

        foreach (string n in extraNames)
        {
            if (string.IsNullOrWhiteSpace(n)) continue;
            if (!_toolDefs.ContainsKey(n)) cmbTool.Items.Add(n);
        }

        if (cmbTool.Items.Count > 0) cmbTool.SelectedIndex = 0;
    }

    /// <summary>选中的刀具在库里有工艺参数时，自动填到界面</summary>
    private void ApplyToolParams()
    {
        string name = cmbTool.Text.Trim();
        if (!_toolDefs.TryGetValue(name, out ToolDef? d)) return;

        bool any = false;

        if (d.Speed.HasValue) { numRpm.Value = Clamp(numRpm, d.Speed.Value); any = true; }
        if (d.Feed.HasValue) { numFeed.Value = Clamp(numFeed, d.Feed.Value); any = true; }
        if (d.DepthPerCut.HasValue) { numDepth.Value = Clamp(numDepth, d.DepthPerCut.Value); any = true; }

        if (any) ToolParamsApplied?.Invoke(this, name);
    }

    /// <summary>把值夹到 NumericUpDown 的合法范围内</summary>
    private static decimal Clamp(NumericUpDown n, double v)
    {
        decimal d = (decimal)v;
        if (d < n.Minimum) d = n.Minimum;
        if (d > n.Maximum) d = n.Maximum;
        return d;
    }

    public void SetBodyText(string text) => txtBody.Text = text;

    public void SetFacesText(string text) => txtFace.Text = text;

    /// <summary>当前选中的刀具名称</summary>
    public string SelectedToolName => cmbTool.Text.Trim();

    // ---------------- 取值 ----------------
    public ToolpathSettings? GetSettings()
    {
        if (string.IsNullOrWhiteSpace(txtName.Text))
        {
            MessageBox.Show("请填写工序名称", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            txtName.Focus();
            return null;
        }

        return new ToolpathSettings
        {
            OperationName = txtName.Text.Trim(),
            OperationType = cmbType.SelectedItem?.ToString() ?? "平面铣",
            ToolName = cmbTool.Text.Trim(),
            BodyName = txtBody.Text.Trim(),
            FaceNames = txtFace.Text.Trim(),
            CutPattern = cmbCutPattern.SelectedItem?.ToString() ?? "跟随部件",
            StepoverType = cmbStepoverType.SelectedItem?.ToString() ?? "恒定",
            CutDepthType = cmbCutDepthType.SelectedItem?.ToString() ?? "恒定",
            FloorSameAsSide = chkFloorSameAsSide.Checked,
            Stepover = numStepover.Value,
            StockSide = numStockSide.Value,
            StockFloor = chkFloorSameAsSide.Checked ? numStockSide.Value : numStockFloor.Value,
            DepthPerCut = numDepth.Value,
            FeedRate = numFeed.Value,
            SpindleRpm = numRpm.Value
        };
    }

    public string SelfTest()
    {
        return $"操作类型: {string.Join(" / ", cmbType.Items.Cast<object>())}\r\n" +
               $"切削模式: {string.Join(" / ", cmbCutPattern.Items.Cast<object>())}\r\n" +
               $"步距模式: {string.Join(" / ", cmbStepoverType.Items.Cast<object>())}\r\n" +
               $"控件数: {Count(this)}";
    }

    private static int Count(Control root)
    {
        int n = 1;
        foreach (Control c in root.Controls) n += Count(c);
        return n;
    }

    private void numStepover_ValueChanged(object sender, EventArgs e)
    {
        throw new System.NotImplementedException();
    }
}
