using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 丝锥切削参数页面：材料 + 丝锥类型 + 规格段 → 推荐转速/进给。
///
/// 数据来源：丝锥转速进给常用对照表.docx（16 组）
/// 用途：建丝锥工序时按材料+直径自动带出转速进给。
/// </summary>
public sealed partial class TapParamPage : UserControl
{
    private readonly BindingList<TapParamDef> _items = new();

    public TapParamPage()
    {
        InitializeComponent();

        btnSave.Font = new Font(btnSave.Font, FontStyle.Bold);
        btnSave.Tag = "primary";

        btnAdd.Click += (_, _) => AddRow();
        btnDelete.Click += (_, _) => DeleteRow();
        btnSave.Click += (_, _) => SaveAll();
        btnReload.Click += (_, _) => Reload();
        btnRestore.Click += (_, _) => RestoreDefaults();

        dgvItems.DataSource = _items;
        dgvItems.CellEndEdit += (_, _) => MarkDirty();

        Reload();
    }

    private void MarkDirty()
    {
        statusLabel.ForeColor = Color.DarkOrange;
        statusLabel.Text = $"共 {_items.Count} 组参数　⚠ 有未保存的修改，请点「保存到数据库」";
    }

    public void Reload()
    {
        if (!ToolDb.EnsureCreated())
        {
            statusLabel.Text = "数据库连接失败: " + ToolDb.LastError;
            statusLabel.ForeColor = Color.Firebrick;
            return;
        }

        List<TapParamDef> list = ToolDb.LoadTapParams();

        _items.RaiseListChangedEvents = false;
        _items.Clear();
        foreach (TapParamDef t in list) _items.Add(t);
        _items.RaiseListChangedEvents = true;
        _items.ResetBindings();

        statusLabel.ForeColor = Color.DimGray;
        statusLabel.Text = $"共 {_items.Count} 组参数（转速 r/min，进给 mm/r）    建丝锥时按材料+直径自动查";
    }

    private void AddRow()
    {
        _items.Add(new TapParamDef
        {
            Material = "新材料",
            Hardness = "",
            ToolType = "高速钢（HSS）",
            SizeRange = "M3-M6",
            RpmLow = 600,
            RpmHigh = 900,
            FeedLow = 0.2,
            FeedHigh = 0.35
        });

        if (dgvItems.Rows.Count > 0)
        {
            dgvItems.ClearSelection();
            int last = dgvItems.Rows.Count - 1;
            dgvItems.Rows[last].Selected = true;
            dgvItems.CurrentCell = dgvItems.Rows[last].Cells[0];
        }

        MarkDirty();
    }

    private void DeleteRow()
    {
        if (dgvItems.SelectedRows.Count == 0) return;

        var idx = new List<int>();
        foreach (DataGridViewRow r in dgvItems.SelectedRows) idx.Add(r.Index);
        idx.Sort();
        idx.Reverse();

        foreach (int i in idx)
            if (i >= 0 && i < _items.Count) _items.RemoveAt(i);

        MarkDirty();
    }

    private void RestoreDefaults()
    {
        if (MessageBox.Show(
                "将用程序内置的 16 组数据（4 种材料 × 2 种丝锥类型 × 2 个规格段）替换当前列表。\n\n" +
                "需要点「保存到数据库」才会真正写入。",
                "恢复默认数据", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;

        List<TapParamDef> defaults = TapParamLibrary.Defaults();

        _items.RaiseListChangedEvents = false;
        _items.Clear();
        foreach (TapParamDef t in defaults) _items.Add(t);
        _items.RaiseListChangedEvents = true;
        _items.ResetBindings();

        MarkDirty();
    }

    private bool SaveAll()
    {
        dgvItems.EndEdit();

        foreach (TapParamDef t in _items)
        {
            if (string.IsNullOrWhiteSpace(t.Material) || string.IsNullOrWhiteSpace(t.SizeRange))
            {
                MessageBox.Show("材料和规格段都不能为空。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (t.RpmHigh < t.RpmLow || t.FeedHigh < t.FeedLow)
            {
                MessageBox.Show($"「{t.Material} / {t.SizeRange}」的上限小于下限，请检查。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        bool ok = ToolDb.SaveTapParams(_items);

        if (ok)
        {
            statusLabel.ForeColor = Color.SeaGreen;
            statusLabel.Text = $"✔ 已保存 {_items.Count} 组参数";
        }
        else
        {
            statusLabel.ForeColor = Color.Firebrick;
            statusLabel.Text = "保存失败: " + ToolDb.LastError;
            MessageBox.Show("保存失败：\n\n" + ToolDb.LastError, "丝锥切削参数",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        return ok;
    }
}
