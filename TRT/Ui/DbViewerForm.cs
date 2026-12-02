using System;
using System.Data;
using System.Data.SqlClient;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 数据库浏览器：左侧列表选表，右侧表格显示数据（只读）。
/// 界面布局在 DbViewerForm.Designer.cs 中，可用设计器编辑。
/// </summary>
public sealed partial class DbViewerForm : Form
{
    private readonly string _connStr;

    public DbViewerForm(string title, string connStr)
    {
        InitializeComponent();

        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { }

        _connStr = connStr;
        Text = title;

        // 交替行底色（设计器里不好表达，放在代码里）
        dgvData.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);

        btnRefresh.Click += (_, _) =>
        {
            LoadTableList();
            if (lstTables.SelectedItem != null) LoadTable(lstTables.SelectedItem.ToString()!);
        };
        btnExportCsv.Click += (_, _) => ExportCsv();
        btnClose.Click += (_, _) => Close();
        lstTables.SelectedIndexChanged += (_, _) =>
        {
            if (lstTables.SelectedItem != null) LoadTable(lstTables.SelectedItem.ToString()!);
        };

        LoadTableList();

        Theme.Apply(this);
    }

    // ---------------- 表列表 ----------------
    private void LoadTableList()
    {
        try
        {
            lstTables.BeginUpdate();
            lstTables.Items.Clear();

            using (var conn = new SqlConnection(_connStr))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
SELECT TABLE_SCHEMA + '.' + TABLE_NAME
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_TYPE = 'BASE TABLE'
ORDER BY TABLE_NAME;";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read()) lstTables.Items.Add(r.GetString(0));
                    }
                }
            }

            lstTables.EndUpdate();

            if (lstTables.Items.Count > 0) lstTables.SelectedIndex = 0;
            else lblStatus.Text = "数据库里没有表";
        }
        catch (Exception ex)
        {
            lblStatus.Text = "读取表列表失败: " + ex.Message;
        }
    }

    // ---------------- 加载表数据 ----------------
    private void LoadTable(string table)
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            var dt = new DataTable();

            using (var conn = new SqlConnection(_connStr))
            using (var da = new SqlDataAdapter("SELECT * FROM " + Quote(table), conn))
            {
                da.Fill(dt);
            }

            dgvData.DataSource = dt;
            lblStatus.Text = $"{table}    共 {dt.Rows.Count} 行 × {dt.Columns.Count} 列";
        }
        catch (Exception ex)
        {
            dgvData.DataSource = null;
            lblStatus.Text = "读取失败: " + ex.Message;
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private static string Quote(string identifier)
    {
        var parts = identifier.Split('.');
        var sb = new StringBuilder();
        foreach (string p in parts)
        {
            if (sb.Length > 0) sb.Append('.');
            sb.Append('[').Append(p.Replace("]", "]]")).Append(']');
        }
        return sb.ToString();
    }

    // ---------------- 导出 CSV ----------------
    private void ExportCsv()
    {
        if (dgvData.DataSource is not DataTable dt || dt.Rows.Count == 0)
        {
            MessageBox.Show("当前表没有数据可导出。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new SaveFileDialog
        {
            Filter = "CSV 文件|*.csv",
            FileName = (lstTables.SelectedItem?.ToString() ?? "table").Replace('.', '_') + ".csv"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var sb = new StringBuilder();

            for (int i = 0; i < dt.Columns.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Esc(dt.Columns[i].ColumnName));
            }
            sb.AppendLine();

            foreach (DataRow row in dt.Rows)
            {
                for (int i = 0; i < dt.Columns.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(Esc(row[i] == DBNull.Value ? "" : row[i]?.ToString() ?? ""));
                }
                sb.AppendLine();
            }

            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
            lblStatus.Text = "已导出: " + dlg.FileName;
        }
        catch (Exception ex)
        {
            MessageBox.Show("导出失败：\n" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string Esc(string s)
    {
        if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
