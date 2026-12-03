using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 刀具库页面：表格增删改，保存到 SQL 数据库。
/// 界面布局在 ToolLibraryPage.Designer.cs 中，可用设计器编辑。
/// </summary>
public sealed partial class ToolLibraryPage : UserControl
{
    private readonly BindingList<ToolDef> _items = new();

    /// <summary>用户在界面上删掉的行（记录 Id，保存时精确删除）</summary>
    private readonly List<int> _deletedIds = new();

    /// <summary>是否有未保存的修改（关闭窗口时用）</summary>
    public bool IsDirty { get; private set; }

    /// <summary>请求从 NX 部件导入刀具（由主窗口处理）</summary>
    public event EventHandler? ImportRequested;

    /// <summary>请求把刀具库导入 NX（由主窗口处理）</summary>
    public event EventHandler? ImportToNxRequested;

    public ToolLibraryPage()
    {
        InitializeComponent();

        // 保存按钮加粗，突出主操作
        btnSave.Font = new Font(btnSave.Font, FontStyle.Bold);
        btnSave.Tag = "primary";         // 主按钮（强调色）

        btnAdd.Click += (_, _) => AddRow();
        btnDelete.Click += (_, _) => DeleteRow();
        btnSave.Click += (_, _) => SaveAll();
        btnImport.Click += (_, _) => ImportRequested?.Invoke(this, EventArgs.Empty);
        btnImportNx.Click += (_, _) => ImportToNxRequested?.Invoke(this, EventArgs.Empty);
        btnReload.Click += (_, _) => Reload();
        btnInfo.Click += (_, _) => OpenFolder();

        dgvTools.DataSource = _items;
        dgvTools.CellEndEdit += (_, _) => MarkDirty();
        dgvTools.CellFormatting += OnCellFormatting;

        Reload();
    }

    private void MarkDirty()
    {
        IsDirty = true;
        statusLabel.ForeColor = Color.DarkOrange;
        statusLabel.Text = $"共 {_items.Count} 把刀具　⚠ 有未保存的修改，请点「保存到数据库」";
    }

    /// <summary>
    /// 「颈径(T型刀)」只有 T 型刀用得上，其他类型显示成灰色，
    /// 避免用户以为平底刀也有这个参数。
    /// </summary>
    private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _items.Count) return;
        if (dgvTools.Columns[e.ColumnIndex].Name != "colNeckDia") return;

        if (_items[e.RowIndex].Type != "T型刀")
            e.CellStyle.ForeColor = Color.Silver;
    }

    // ---------------- 载入 ----------------
    public void Reload()
    {
        if (!ToolDb.EnsureCreated())
        {
            statusLabel.Text = "数据库连接失败: " + ToolDb.LastError;
            statusLabel.ForeColor = Color.Firebrick;
            MessageBox.Show("无法连接刀具数据库：\n\n" + ToolDb.LastError +
                            "\n\n请确认已安装 SQL Server LocalDB。",
                "刀具库", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        statusLabel.ForeColor = Color.DimGray;

        List<ToolDef> tools = ToolDb.Load();

        _items.RaiseListChangedEvents = false;
        _items.Clear();
        foreach (ToolDef t in tools) _items.Add(t);
        _items.RaiseListChangedEvents = true;
        _items.ResetBindings();

        _deletedIds.Clear();   // 重新载入后，之前的删除记录作废

        IsDirty = false;

        statusLabel.Text = $"共 {_items.Count} 把刀具    数据库: {ToolDb.DatabaseName} ({ToolDb.InstanceName})";
    }

    // ---------------- 增删 ----------------
    private void AddRow()
    {
        var t = new ToolDef { Name = "新刀具", Type = "平底", Diameter = 6, Corner = 0 };
        _items.Add(t);

        if (dgvTools.Rows.Count > 0)
        {
            dgvTools.ClearSelection();
            int last = dgvTools.Rows.Count - 1;
            dgvTools.Rows[last].Selected = true;
            dgvTools.CurrentCell = dgvTools.Rows[last].Cells[0];
        }
        MarkDirty();
    }

    private void DeleteRow()
    {
        if (dgvTools.SelectedRows.Count == 0) return;

        var idx = new List<int>();
        foreach (DataGridViewRow r in dgvTools.SelectedRows) idx.Add(r.Index);
        idx.Sort();
        idx.Reverse();

        foreach (int i in idx)
        {
            if (i < 0 || i >= _items.Count) continue;

            ToolDef t = _items[i];
            if (t.Id > 0) _deletedIds.Add(t.Id);   // 只记已入库的，新加的不用记
            _items.RemoveAt(i);
        }
        MarkDirty();
    }

    // ---------------- 保存 ----------------
    private bool SaveAll()
    {
        dgvTools.EndEdit();

        foreach (ToolDef t in _items)
        {
            if (string.IsNullOrWhiteSpace(t.Name))
            {
                MessageBox.Show("存在名称为空的刀具，请先填写。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        bool ok = ToolDb.SaveChanges(_items, _deletedIds);

        if (ok)
        {
            _deletedIds.Clear();   // 保存成功后清空删除记录
            IsDirty = false;
            statusLabel.ForeColor = Color.SeaGreen;
            statusLabel.Text = $"✔ 已保存 {_items.Count} 把刀具到数据库 {ToolDb.DatabaseName}";
            MessageBox.Show($"已保存 {_items.Count} 把刀具。", "保存成功",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            statusLabel.ForeColor = Color.Firebrick;
            statusLabel.Text = "保存失败: " + ToolDb.LastError;
            MessageBox.Show("保存失败：\n\n" + ToolDb.LastError, "刀具库",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        return ok;
    }

    // ---------------- 导入合并 ----------------
    public (int updated, int added) ApplyImported(List<ToolDef> imported)
    {
        var existing = new List<ToolDef>(_items);
        var res = ToolImporter.Merge(existing, imported);

        _items.RaiseListChangedEvents = false;
        _items.Clear();
        foreach (ToolDef t in existing) _items.Add(t);
        _items.RaiseListChangedEvents = true;
        _items.ResetBindings();

        statusLabel.ForeColor = Color.DarkOrange;
        statusLabel.Text = $"导入完成：更新 {res.updated} 把，新增 {res.added} 把　⚠ 请点「保存到数据库」";
        return res;
    }

    // ---------------- 库信息 ----------------
    private void OpenFolder()
    {
        MessageBox.Show(
            "刀具库使用 SQL Server LocalDB 存储。\n\n" +
            "实例: " + ToolDb.InstanceName + "\n" +
            "数据库: " + ToolDb.DatabaseName + "\n" +
            "连接: " + ToolDb.Describe() + "\n\n" +
            "可以用 SQL Server Management Studio 或 DataGrip 连接该实例查看。",
            "刀具库信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>取当前刀具库里的刀具名称</summary>
    public List<string> GetToolNames()
    {
        var list = new List<string>();
        foreach (ToolDef t in _items) list.Add(t.Name);
        return list;
    }

    /// <summary>外部（主窗口）回写状态栏</summary>
    public void SetStatus(string text, bool ok)
    {
        statusLabel.Text = text;
        statusLabel.ForeColor = ok ? Color.SeaGreen : Color.DimGray;
    }

    /// <summary>
    /// 取要导入 NX 的刀具：有选中行就导入选中的，没选中就导入全部。
    /// </summary>
    public List<ToolDef> GetToolsForImport()
    {
        var selected = new List<ToolDef>();

        if (dgvTools.SelectedRows.Count > 0)
        {
            foreach (DataGridViewRow r in dgvTools.SelectedRows)
            {
                int i = r.Index;
                if (i >= 0 && i < _items.Count) selected.Add(_items[i]);
            }
        }

        return selected.Count > 0 ? selected : new List<ToolDef>(_items);
    }
}
