using System;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 独立弹出的参数对话框（包装 ToolpathPanel）。
/// 界面布局在 ToolpathDialog.Designer.cs 中，可用设计器编辑。
/// </summary>
public sealed partial class ToolpathDialog : Form
{
    public ToolpathSettings? Result { get; private set; }

    public ToolpathDialog()
    {
        InitializeComponent();
        btnOk.Click += (_, _) => OnOk();

        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { }

        Theme.Apply(this);
    }

    private void OnOk()
    {
        ToolpathSettings? s = toolpathPanel.GetSettings();
        if (s == null) return;

        Result = s;
        DialogResult = DialogResult.OK;
        Close();
    }

    public string SelfTest() => toolpathPanel.SelfTest();

    private void toolpathPanel_Load(object sender, EventArgs e)
    {
        throw new System.NotImplementedException();
    }
}
