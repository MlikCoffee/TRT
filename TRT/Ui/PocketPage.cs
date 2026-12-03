using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 刀槽库页面：管理机床刀位（刀槽号 / 名称 / 容量）。
///
/// 容量(Capacity)属于刀槽不属于刀具，所以单独一个页面管理。
/// 建刀时会按刀具的 PocketNo 找到对应刀槽，并把这里的容量写进 NX。
/// </summary>
public sealed partial class PocketPage : UserControl
{
    private readonly BindingList<PocketDef> _items = new();

    /// <summary>是否有未保存的修改（关闭窗口时用）</summary>
    public bool IsDirty { get; private set; }

    public PocketPage()
    {
        InitializeComponent();

        btnSave.Font = new Font(btnSave.Font, FontStyle.Bold);
        btnSave.Tag = "primary";

        btnAdd.Click += (_, _) => AddRow();
        btnDelete.Click += (_, _) => DeleteRow();
        btnSave.Click += (_, _) => SaveAll();
        btnReload.Click += (_, _) => Reload();

        dgvPockets.DataSource = _items;
        dgvPockets.CellEndEdit += (_, _) => MarkDirty();

        Reload();
    }

    private void MarkDirty()
    {
        IsDirty = true;
        statusLabel.ForeColor = Color.DarkOrange;
        statusLabel.Text = $"共 {_items.Count} 个刀槽　⚠ 有未保存的修改，请点「保存到数据库」";
    }

    public void Reload()
    {
        if (!ToolDb.EnsureCreated())
        {
            statusLabel.Text = "数据库连接失败: " + ToolDb.LastError;
            statusLabel.ForeColor = Color.Firebrick;
            return;
        }

        List<PocketDef> list = ToolDb.LoadPockets();

        _items.RaiseListChangedEvents = false;
        _items.Clear();
        foreach (PocketDef p in list) _items.Add(p);
        _items.RaiseListChangedEvents = true;
        _items.ResetBindings();

        statusLabel.ForeColor = Color.DimGray;
        statusLabel.Text = $"共 {_items.Count} 个刀槽    数据库: {ToolDb.DatabaseName}";
        IsDirty = false;
    }

    private void AddRow()
    {
        // 自动给一个没被占用的刀槽号
        int no = 1;
        while (true)
        {
            bool used = false;
            foreach (PocketDef p in _items) if (p.PocketNo == no) { used = true; break; }
            if (!used) break;
            no++;
        }

        _items.Add(new PocketDef { PocketNo = no, Name = "新刀槽", Capacity = 10 });

        if (dgvPockets.Rows.Count > 0)
        {
            dgvPockets.ClearSelection();
            int last = dgvPockets.Rows.Count - 1;
            dgvPockets.Rows[last].Selected = true;
            dgvPockets.CurrentCell = dgvPockets.Rows[last].Cells[0];
        }

        MarkDirty();
    }

    private void DeleteRow()
    {
        if (dgvPockets.SelectedRows.Count == 0) return;

        var idx = new List<int>();
        foreach (DataGridViewRow r in dgvPockets.SelectedRows) idx.Add(r.Index);
        idx.Sort();
        idx.Reverse();

        foreach (int i in idx)
            if (i >= 0 && i < _items.Count) _items.RemoveAt(i);

        MarkDirty();
    }

    private bool SaveAll()
    {
        dgvPockets.EndEdit();

        // 刀槽号不能重复
        var seen = new HashSet<int>();
        foreach (PocketDef p in _items)
        {
            if (!seen.Add(p.PocketNo))
            {
                MessageBox.Show($"刀槽号 {p.PocketNo} 重复了，请改成唯一值。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (string.IsNullOrWhiteSpace(p.Name))
            {
                MessageBox.Show("存在名称为空的刀槽，请先填写。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        bool ok = ToolDb.SavePockets(_items);

        if (ok)
        {
            IsDirty = false;
            statusLabel.ForeColor = Color.SeaGreen;
            statusLabel.Text = $"✔ 已保存 {_items.Count} 个刀槽";
        }
        else
        {
            statusLabel.ForeColor = Color.Firebrick;
            statusLabel.Text = "保存失败: " + ToolDb.LastError;
            MessageBox.Show("保存失败：\n\n" + ToolDb.LastError, "刀槽库",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        return ok;
    }
}
