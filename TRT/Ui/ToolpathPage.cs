using System;

namespace TRT;

/// <summary>
/// 刀路创建页：参数面板 + 创建按钮。
/// 界面布局在 ToolpathPage.Designer.cs 中，可用设计器编辑。
/// </summary>
public sealed partial class ToolpathPage : System.Windows.Forms.UserControl
{
    /// <summary>点击「创建刀路」</summary>
    public event EventHandler? CreateRequested;

    public ToolpathPage()
    {
        InitializeComponent();
        btnCreate.Tag = "primary";       // 主按钮（强调色）
        btnCreate.Click += (_, _) => CreateRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>参数面板（外部需要回填刀具 / 几何文本、取参数）</summary>
    public ToolpathPanel Panel => toolpathPanel;

    /// <summary>启用/禁用「创建刀路」按钮（忙时禁用）</summary>
    public void SetCreateEnabled(bool enabled) => btnCreate.Enabled = enabled;
}
