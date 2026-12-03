using System;
using System.Drawing;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 独立窗口：把某个页面装进一个真正的 Form。
///
/// 为什么用窗口而不是嵌入主界面：
///   · 刀具库和刀槽库可以同时开着对照着改
///   · 数据库浏览器本来就是模态窗口，风格统一
///
/// 关闭时会检查未保存修改（由调用方传入 IsDirty 判断函数）。
/// </summary>
public sealed class PageWindow : Form
{
    private readonly Func<bool>? _isDirty;

    public PageWindow(string title, Control page, Size size, Func<bool>? isDirty = null)
    {
        _isDirty = isDirty;

        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        Size = size;
        MinimumSize = new Size(720, 460);
        Font = new Font("Microsoft YaHei UI", 9F);
        BackColor = Theme.WindowBg;
        ShowIcon = false;
        KeyPreview = true;

        page.Dock = DockStyle.Fill;
        Controls.Add(page);

        Theme.Apply(this);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_isDirty != null && _isDirty())
        {
            DialogResult r = MessageBox.Show(
                this,
                "这个窗口里有未保存的修改。\r\n\r\n关闭会丢失这些修改，确定关闭吗？",
                Text,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (r != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        base.OnFormClosing(e);
    }
}
