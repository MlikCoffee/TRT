using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 丝锥标准规格页面。
///
/// 左侧是两级树（级联筛选）：
///
///     公制（40）
///       粗牙（20）
///       细牙（20）
///     英制（0）
///     德标（0）
///
/// 点「公制」→ 右边列出公制全部；
/// 点「粗牙」→ 右边只列公制粗牙的规格。
///
/// 建丝锥刀时，程序按「公称直径」查标准螺距（公制粗牙优先）。
/// </summary>
public sealed partial class TapStandardPage : UserControl
{
    /// <summary>全量数据（保存时用这个，不是筛选后的视图）</summary>
    private readonly List<TapStandardDef> _all = new();

    /// <summary>当前选中节点筛出来的行</summary>
    private readonly BindingList<TapStandardDef> _view = new();

    /// <summary>当前选中的 标准体系 / 牙型（新增行时用）</summary>
    private string _selStandard = "公制";
    private string _selCategory = "";

    public TapStandardPage()
    {
        InitializeComponent();

        btnSave.Font = new Font(btnSave.Font, FontStyle.Bold);
        btnSave.Tag = "primary";

        btnAdd.Click += (_, _) => AddRow();
        btnDelete.Click += (_, _) => DeleteRow();
        btnSave.Click += (_, _) => SaveAll();
        btnReload.Click += (_, _) => Reload();
        btnRestore.Click += (_, _) => RestoreDefaults();

        dgvItems.DataSource = _view;
        dgvItems.CellEndEdit += (_, _) => MarkDirty();

        tree.AfterSelect += (_, e) => ApplyNode(e.Node);

        Reload();
    }

    private void MarkDirty()
    {
        statusLabel.ForeColor = Color.DarkOrange;
        statusLabel.Text = $"全库 {_all.Count} 条　⚠ 有未保存的修改";
    }

    public void Reload()
    {
        if (!ToolDb.EnsureCreated())
        {
            statusLabel.Text = "数据库连接失败: " + ToolDb.LastError;
            statusLabel.ForeColor = Color.Firebrick;
            return;
        }

        List<TapStandardDef> list = ToolDb.LoadTapStandards();

        _all.Clear();
        _all.AddRange(list);

        BuildTree();
    }

    // ------------------------------------------------------------------
    // 左树：标准体系 → 牙型
    // ------------------------------------------------------------------
    private void BuildTree()
    {
        // 记住当前选择
        string keepStd = _selStandard;
        string keepCat = _selCategory;

        tree.BeginUpdate();
        tree.Nodes.Clear();

        foreach (string std in TapStandardLibrary.Systems)
        {
            List<TapStandardDef> ofStd = _all.Where(t => t.Standard == std).ToList();

            var stdNode = new TreeNode($"{std}（{ofStd.Count}）")
            {
                Tag = new[] { "std", std, "" }
            };

            // 只有该体系下真的有的牙型才显示子节点
            foreach (string cat in TapStandardLibrary.Categories)
            {
                int n = ofStd.Count(t => t.Category == cat);
                if (n == 0) continue;

                stdNode.Nodes.Add(new TreeNode($"{cat}（{n}）")
                {
                    Tag = new[] { "cat", std, cat }
                });
            }

            tree.Nodes.Add(stdNode);
        }

        tree.ExpandAll();
        tree.EndUpdate();

        // 恢复选择：优先原来的牙型节点，其次标准节点，最后第一个
        TreeNode? target = null;
        foreach (TreeNode n in tree.Nodes)
        {
            var tag = (string[])n.Tag!;
            if (tag[1] != keepStd) continue;

            target = n;
            if (keepCat.Length > 0)
            {
                foreach (TreeNode c in n.Nodes)
                {
                    var ct = (string[])c.Tag!;
                    if (ct[2] == keepCat) { target = c; break; }
                }
            }
            break;
        }

        if (target != null) tree.SelectedNode = target;
        else if (tree.Nodes.Count > 0) tree.SelectedNode = tree.Nodes[0];
    }

    private void ApplyNode(TreeNode? node)
    {
        if (node == null) return;

        var tag = (string[]?)node.Tag;
        if (tag == null) return;

        _selStandard = tag[1];
        _selCategory = tag[2];

        var rows = _all.Where(t => t.Standard == _selStandard);

        if (_selCategory.Length > 0)
            rows = rows.Where(t => t.Category == _selCategory);

        _view.RaiseListChangedEvents = false;
        _view.Clear();
        foreach (TapStandardDef t in rows.OrderBy(t => t.NominalDia).ThenBy(t => t.Pitch))
            _view.Add(t);
        _view.RaiseListChangedEvents = true;
        _view.ResetBindings();

        string title = _selCategory.Length > 0
            ? $"{_selStandard} / {_selCategory}"
            : _selStandard;

        statusLabel.ForeColor = Color.DimGray;
        statusLabel.Text = $"{title}：{_view.Count} 条    全库 {_all.Count} 条";
    }

    // ------------------------------------------------------------------
    // 增删改
    // ------------------------------------------------------------------
    private void AddRow()
    {
        string cat = _selCategory.Length > 0 ? _selCategory : "粗牙";

        var item = new TapStandardDef
        {
            Name = "M?",
            NominalDia = 6,
            Pitch = 1.0,
            Standard = _selStandard,
            Category = cat
        };

        _all.Add(item);

        // 重建树（数量变了），再选中新行
        BuildTree();

        for (int i = 0; i < _view.Count; i++)
        {
            if (!ReferenceEquals(_view[i], item)) continue;
            dgvItems.ClearSelection();
            dgvItems.Rows[i].Selected = true;
            dgvItems.CurrentCell = dgvItems.Rows[i].Cells[0];
            break;
        }

        MarkDirty();
    }

    private void DeleteRow()
    {
        if (dgvItems.SelectedRows.Count == 0) return;

        var victims = new List<TapStandardDef>();
        foreach (DataGridViewRow r in dgvItems.SelectedRows)
        {
            int i = r.Index;
            if (i >= 0 && i < _view.Count) victims.Add(_view[i]);
        }

        foreach (TapStandardDef v in victims) _all.Remove(v);

        BuildTree();
        MarkDirty();
    }

    /// <summary>恢复为程序内置的默认数据（覆盖全库，需确认）</summary>
    private void RestoreDefaults()
    {
        if (MessageBox.Show(
                "将用程序内置的标准数据（公制粗牙 + 公制细牙）替换全库内容。\n\n" +
                "注意：需要点「保存到数据库」才会真正写入。",
                "恢复默认标准", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;

        _all.Clear();
        _all.AddRange(TapStandardLibrary.Defaults());

        _selStandard = "公制";
        _selCategory = "";
        BuildTree();
        MarkDirty();
    }

    private bool SaveAll()
    {
        dgvItems.EndEdit();

        var seen = new HashSet<string>();
        foreach (TapStandardDef t in _all)
        {
            if (string.IsNullOrWhiteSpace(t.Name))
            {
                MessageBox.Show("存在规格名为空的记录，请先填写。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!seen.Add(t.Name))
            {
                MessageBox.Show($"规格名「{t.Name}」重复了。\n\n" +
                                "全表规格名必须唯一——细牙要带上螺距，如 M8×1.0。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (t.Pitch <= 0)
            {
                MessageBox.Show($"规格「{t.Name}」的螺距必须大于 0。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        bool ok = ToolDb.SaveTapStandards(_all);

        if (ok)
        {
            statusLabel.ForeColor = Color.SeaGreen;
            statusLabel.Text = $"✔ 已保存 {_all.Count} 条丝锥规格";
        }
        else
        {
            statusLabel.ForeColor = Color.Firebrick;
            statusLabel.Text = "保存失败: " + ToolDb.LastError;
            MessageBox.Show("保存失败：\n\n" + ToolDb.LastError, "丝锥标准",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        return ok;
    }
}
