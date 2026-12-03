using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 通用「入口页」：用卡片形式列出子功能，点卡片或按钮进入。
///
/// 用于「工具库」「文档库」这两个父节点。
/// 卡片布局是流式的，窗口变宽会自动换行。
/// </summary>
public sealed class HubPage : UserControl
{
    /// <summary>点了某张卡片（参数是卡片的 key）</summary>
    public event EventHandler<string>? CardOpened;

    private readonly Label _title;
    private readonly Label _subtitle;
    private readonly FlowLayoutPanel _cards;

    public HubPage(string title, string subtitle)
    {
        BackColor = Theme.WindowBg;

        _title = new Label
        {
            Text = title,
            Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(24, 20)
        };

        _subtitle = new Label
        {
            Text = subtitle,
            Font = new Font("Microsoft YaHei UI", 9F),
            ForeColor = Theme.TextMuted,
            AutoSize = true,
            Location = new Point(26, 56)
        };

        _cards = new FlowLayoutPanel
        {
            Location = new Point(24, 92),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Size = new Size(900, 420),
            AutoScroll = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true
        };

        Controls.Add(_title);
        Controls.Add(_subtitle);
        Controls.Add(_cards);

        Resize += (_, _) => _cards.Width = Math.Max(400, Width - 48);
    }

    /// <summary>加一张卡片</summary>
    public void AddCard(string key, string title, string desc)
    {
        var card = new Panel
        {
            Size = new Size(400, 150),
            Margin = new Padding(0, 0, 20, 20),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };

        var t = new Label
        {
            Text = title,
            Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(20, 20)
        };

        var d = new Label
        {
            Text = desc,
            Font = new Font("Microsoft YaHei UI", 9F),
            ForeColor = Theme.TextMuted,
            AutoSize = false,
            Size = new Size(360, 46),
            Location = new Point(20, 52)
        };

        var b = new Button
        {
            Text = "打开",
            Size = new Size(84, 30),
            Location = new Point(296, 104),
            Tag = "primary",
            UseVisualStyleBackColor = true
        };

        b.Click += (_, _) => CardOpened?.Invoke(this, key);

        card.Controls.Add(t);
        card.Controls.Add(d);
        card.Controls.Add(b);
        _cards.Controls.Add(card);

        Theme.Apply(card);
    }
}
