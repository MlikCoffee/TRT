using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// Windows 11 风格主题（浅色）。
///
/// 设计原则：
///   · 不替换控件类型，只在运行时设置属性 → 设计器仍可正常编辑
///   · 颜色集中在这里，改一处全局生效
///   · 圆角通过 Region 实现（小半径下锯齿不明显）
///
/// 用法：窗体构造末尾调用 Theme.Apply(this) 即可递归主题化整棵控件树。
/// </summary>
internal static class Theme
{
    // ---- 配色（取自 Windows 11 浅色主题）----
    public static readonly Color WindowBg   = Color.FromArgb(243, 243, 243); // 窗口底
    public static readonly Color CardBg     = Color.FromArgb(255, 255, 255); // 卡片/输入框
    public static readonly Color SurfaceBg  = Color.FromArgb(250, 250, 250); // 表头/浅层
    public static readonly Color Border     = Color.FromArgb(214, 214, 214); // 控件描边
    public static readonly Color BorderSoft = Color.FromArgb(232, 232, 232); // 分隔线
    public static readonly Color Text       = Color.FromArgb(26, 26, 26);    // 主文字
    public static readonly Color TextMuted  = Color.FromArgb(93, 93, 93);    // 次要文字

    public static readonly Color Accent      = Color.FromArgb(0, 103, 192);   // 强调色
    public static readonly Color AccentHover = Color.FromArgb(25, 117, 197);
    public static readonly Color AccentPress = Color.FromArgb(0, 90, 168);

    public static readonly Color BtnBg      = Color.FromArgb(253, 253, 253);
    public static readonly Color BtnHover   = Color.FromArgb(246, 246, 246);
    public static readonly Color BtnPress   = Color.FromArgb(239, 239, 239);

    public static readonly Color LogBg      = Color.FromArgb(30, 30, 30);    // 日志区（深色卡片）
    public static readonly Color LogText    = Color.FromArgb(232, 232, 232);

    /// <summary>基础字体：中文用雅黑，西文回落到 Segoe UI</summary>
    public static Font BaseFont(float size = 9F) =>
        new Font("Microsoft YaHei UI", size, FontStyle.Regular, GraphicsUnit.Point);

    // ------------------------------------------------------------------
    // 入口
    // ------------------------------------------------------------------
    public static void Apply(Control root)
    {
        if (root is Form f)
        {
            f.BackColor = WindowBg;
        }

        foreach (Control c in root.Controls)
        {
            Style(c);
            Apply(c);          // 递归（含 UserControl 子树）
        }
    }

    // ------------------------------------------------------------------
    // 分流
    // ------------------------------------------------------------------
    private static void Style(Control c)
    {
        switch (c)
        {
            case Button b:            StyleButton(b);           break;
            case TextBox t:           StyleTextBox(t);          break;
            case ComboBox cb:         StyleCombo(cb);           break;
            case NumericUpDown n:     StyleNumeric(n);          break;
            case CheckBox chk:        StyleCheck(chk);          break;
            case TreeView tv:         StyleTree(tv);            break;
            case DataGridView g:      StyleGrid(g);             break;
            case Label lb:            StyleLabel(lb);           break;

            // 注意：这两个是 Panel 的子类，必须排在 Panel 之前，否则永远匹配不到
            case TableLayoutPanel tp: if (tp.BackColor == SystemColors.Control) tp.BackColor = Color.Transparent; break;
            case FlowLayoutPanel fp:  if (fp.BackColor == SystemColors.Control) fp.BackColor = Color.Transparent; break;

            case Panel p:             StylePanel(p);            break;
        }
    }

    // ------------------------------------------------------------------
    // 按钮
    // ------------------------------------------------------------------
    private static void StyleButton(Button b)
    {
        // 主按钮靠 Tag 显式标记（Tag = "primary"），不用颜色猜测
        bool isPrimary = string.Equals(b.Tag as string, "primary", StringComparison.OrdinalIgnoreCase);

        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 1;
        b.UseVisualStyleBackColor = false;
        b.Cursor = Cursors.Hand;
        b.TextAlign = ContentAlignment.MiddleCenter;

        if (isPrimary)
        {
            b.BackColor = Accent;
            b.ForeColor = Color.White;
            b.FlatAppearance.BorderColor = Accent;
            b.FlatAppearance.MouseOverBackColor = AccentHover;
            b.FlatAppearance.MouseDownBackColor = AccentPress;
        }
        else
        {
            b.BackColor = BtnBg;
            b.ForeColor = Text;
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.MouseOverBackColor = BtnHover;
            b.FlatAppearance.MouseDownBackColor = BtnPress;
        }

        // 中文字体行高较大，按钮太矮会把字切掉（实测 24px 高会裁掉上下各约 2px）
        if (b.Dock != DockStyle.Fill && b.Height < 30) b.Height = 30;
        b.TextAlign = ContentAlignment.MiddleCenter;

        Round(b, 6);
    }

    // ------------------------------------------------------------------
    // 输入类
    // ------------------------------------------------------------------
    private static void StyleTextBox(TextBox t)
    {
        // 深色日志框保持深色，只统一字体与前景色
        if (t.BackColor.GetBrightness() < 0.3f)
        {
            t.BackColor = LogBg;
            t.ForeColor = LogText;
            t.BorderStyle = BorderStyle.None;
        }
        else
        {
            t.BackColor = CardBg;
            t.ForeColor = Text;
            t.BorderStyle = BorderStyle.FixedSingle;
        }
    }

    private static void StyleCombo(ComboBox cb)
    {
        cb.FlatStyle = FlatStyle.Flat;
        cb.BackColor = CardBg;
        cb.ForeColor = Text;
    }

    private static void StyleNumeric(NumericUpDown n)
    {
        n.BackColor = CardBg;
        n.ForeColor = Text;
        n.BorderStyle = BorderStyle.FixedSingle;
    }

    private static void StyleCheck(CheckBox chk)
    {
        chk.FlatStyle = FlatStyle.Flat;
        chk.ForeColor = Text;
        chk.BackColor = Color.Transparent;
    }

    // ------------------------------------------------------------------
    // 列表 / 表格
    // ------------------------------------------------------------------
    private static void StyleTree(TreeView tv)
    {
        tv.BackColor = CardBg;
        tv.ForeColor = Text;
        tv.BorderStyle = BorderStyle.None;
        tv.ItemHeight = 30;
        tv.ShowLines = false;
        tv.ShowPlusMinus = true;
        tv.HideSelection = false;
        tv.FullRowSelect = true;
    }

    private static void StyleGrid(DataGridView g)
    {
        g.BorderStyle = BorderStyle.None;
        g.BackgroundColor = CardBg;
        g.GridColor = BorderSoft;
        g.EnableHeadersVisualStyles = false;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;

        g.ColumnHeadersDefaultCellStyle.BackColor = SurfaceBg;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Text;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = SurfaceBg;
        g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Text;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        g.ColumnHeadersHeight = 34;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;

        g.DefaultCellStyle.BackColor = CardBg;
        g.DefaultCellStyle.ForeColor = Text;
        g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(229, 241, 251);
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);

        g.AlternatingRowsDefaultCellStyle.BackColor = SurfaceBg;
        g.RowTemplate.Height = 30;
        g.RowHeadersVisible = false;
    }

    // ------------------------------------------------------------------
    // 容器 / 文字
    // ------------------------------------------------------------------
    private static void StyleLabel(Label lb)
    {
        // 保留代码里动态设置的状态色（绿/橙/红），只把默认灰改成主题灰
        if (lb.ForeColor == Color.DimGray || lb.ForeColor == SystemColors.ControlText)
            lb.ForeColor = TextMuted;
    }

    private static void StylePanel(Panel p)
    {
        // 只改「没设过颜色」的面板；显式设过色的（白色内容区、深色区）保持不动
        if (p.BackColor == SystemColors.Control) p.BackColor = WindowBg;
    }

    // ------------------------------------------------------------------
    // 圆角
    // ------------------------------------------------------------------
    /// <summary>给控件套一个圆角 Region（半径 radius 像素）</summary>
    public static void Round(Control c, int radius)
    {
        if (c.Width <= 0 || c.Height <= 0) return;

        var path = new GraphicsPath();
        int d = radius * 2;

        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(c.Width - d - 1, 0, d, d, 270, 90);
        path.AddArc(c.Width - d - 1, c.Height - d - 1, d, d, 0, 90);
        path.AddArc(0, c.Height - d - 1, d, d, 90, 90);
        path.CloseFigure();

        c.Region = new Region(path);
    }
}
