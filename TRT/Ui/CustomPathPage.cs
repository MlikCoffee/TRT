using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 自定义刀轨页：堆焊 / 搅拌摩擦焊。
/// 自己算点位 → 生成 CLSF → 导入 NX（不依赖 NX 任何切削策略）。
/// 界面布局在 CustomPathPage.Designer.cs 中，可用设计器编辑。
/// </summary>
public sealed partial class CustomPathPage : UserControl
{
    /// <summary>请求把 CLSF 导入 NX（参数为文件路径，由主窗口执行）</summary>
    public event EventHandler<string>? ImportRequested;

    private string? _lastFile;

    public CustomPathPage()
    {
        InitializeComponent();

        cmbMode.SelectedIndex = 0;
        cmbMode.SelectedIndexChanged += (_, _) => ApplyMode();

        btnGenerate.Click += (_, _) => Generate();
        btnImport.Click += (_, _) => ImportToNx();
        btnFolder.Click += (_, _) =>
            Process.Start("explorer.exe", CustomPath.DefaultFolder);

        ApplyMode();
    }

    /// <summary>当前选中的路径模式</summary>
    public PathMode SelectedMode =>
        cmbMode.SelectedIndex == 1 ? PathMode.Line : PathMode.Raster;

    /// <summary>按界面取值</summary>
    public PathParams BuildParams() => new()
    {
        Mode = SelectedMode,
        StartX = (double)numStartX.Value,
        StartY = (double)numStartY.Value,
        StartZ = (double)numStartZ.Value,
        Length = (double)numLength.Value,
        Width = (double)numWidth.Value,
        Pitch = (double)numPitch.Value,
        AngleDeg = (double)numAngle.Value,
        EndX = (double)numEndX.Value,
        EndY = (double)numEndY.Value,
        EndZ = (double)numEndZ.Value,
        Layers = (int)numLayers.Value,
        LayerHeight = (double)numLayerH.Value,
        Feed = (double)numFeed.Value,
        Rpm = (double)numRpm.Value
    };

    /// <summary>模式切换：启用/禁用对应字段</summary>
    private void ApplyMode()
    {
        bool raster = SelectedMode == PathMode.Raster;

        numLength.Enabled = raster;
        numWidth.Enabled = raster;
        numPitch.Enabled = raster;
        numAngle.Enabled = raster;

        numEndX.Enabled = !raster;
        numEndY.Enabled = !raster;
        numEndZ.Enabled = !raster;

        SetStatus(raster
            ? "平面往复扫描：填长度、宽度、道间距"
            : "直线焊缝：填起点和终点", false);
    }

    /// <summary>生成 CLSF，返回文件路径</summary>
    private string Generate()
    {
        try
        {
            PathParams p = BuildParams();
            var points = CustomPath.Generate(p);

            if (points.Count < 2)
            {
                SetStatus("点太少，检查参数", false);
                return "";
            }

            string name = $"TRT_{(p.Mode == PathMode.Line ? "LINE" : "RASTER")}_{DateTime.Now:yyyyMMdd_HHmmss}.clsf";
            string file = Path.Combine(CustomPath.DefaultFolder, name);

            CustomPath.WriteClsf(points, p, file);
            _lastFile = file;

            SetStatus($"✔ {points.Count} 个点  →  {name}", true);
            return file;
        }
        catch (Exception ex)
        {
            SetStatus("生成失败: " + ex.Message, false);
            return "";
        }
    }

    /// <summary>导入 NX（没有现成文件就先生成）</summary>
    private void ImportToNx()
    {
        string file = _lastFile != null && File.Exists(_lastFile) ? _lastFile : Generate();
        if (string.IsNullOrEmpty(file)) return;

        ImportRequested?.Invoke(this, file);
    }

    /// <summary>外部（主窗口）回写状态</summary>
    public void SetStatus(string text, bool ok)
    {
        lblStatus.Text = text;
        lblStatus.ForeColor = ok ? System.Drawing.Color.SeaGreen : System.Drawing.Color.DimGray;
    }

    /// <summary>最近生成的 CLSF 路径</summary>
    public string? LastFile => _lastFile;
}
