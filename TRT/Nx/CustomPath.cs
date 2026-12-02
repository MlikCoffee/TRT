using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TRT;

/// <summary>路径生成模式</summary>
public enum PathMode
{
    /// <summary>平面往复扫描（堆焊面覆盖）</summary>
    Raster,

    /// <summary>直线焊缝（搅拌摩擦焊）</summary>
    Line
}

/// <summary>一个刀轨点</summary>
public struct PathPoint
{
    public double X, Y, Z;

    public PathPoint(double x, double y, double z) { X = x; Y = y; Z = z; }

    public override string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "({0:F3}, {1:F3}, {2:F3})", X, Y, Z);
}

/// <summary>自定义刀轨参数</summary>
public sealed class PathParams
{
    public PathMode Mode = PathMode.Raster;

    // 通用
    public double StartX = 0;
    public double StartY = 0;
    public double StartZ = 0;

    public int Layers = 1;
    public double LayerHeight = 1.0;
    public double Feed = 800;      // 行走速度 mm/min
    public double Rpm = 1500;      // 主轴转速

    // 往复扫描专用
    public double Length = 200;
    public double Width = 150;
    public double Pitch = 3;       // 道间距
    public double AngleDeg = 0;    // 扫描方向角

    // 直线焊缝专用
    public double EndX = 200;
    public double EndY = 0;
    public double EndZ = 0;

    // 刀具信息（写进 CLSF 的 TLDATA；堆焊/FSW 可填焊枪/搅拌头直径）
    public string ToolName = "TRT_TOOL";
    public double ToolDiameter = 10.0;
    public double ToolCorner = 0.0;
    public double ToolHeight = 50.0;

    public override string ToString()
    {
        if (Mode == PathMode.Line)
            return $"直线焊缝 ({StartX},{StartY},{StartZ}) → ({EndX},{EndY},{EndZ})  " +
                   $"{Layers} 层 层高{LayerHeight}  速度{Feed}  转速{Rpm}";

        return $"往复扫描 长{Length}×宽{Width} 道间距{Pitch} 角度{AngleDeg}°  " +
               $"{Layers} 层 层高{LayerHeight}  速度{Feed}  转速{Rpm}";
    }
}

/// <summary>
/// 自定义刀轨生成器：按工艺算出点位，再写成 CLSF 交给 NX 导入。
/// 不依赖 NX 的任何切削策略。
/// </summary>
public static class CustomPath
{
    // ------------------------------------------------------------------
    // 路径生成
    // ------------------------------------------------------------------
    public static List<PathPoint> Generate(PathParams p) =>
        p.Mode == PathMode.Line ? Line(p) : Raster(p);

    /// <summary>平面往复扫描：蛇形覆盖一个矩形区域，逐层抬升</summary>
    public static List<PathPoint> Raster(PathParams p)
    {
        var pts = new List<PathPoint>();

        double pitch = p.Pitch <= 0 ? 1 : p.Pitch;
        int lines = (int)Math.Floor(p.Width / pitch) + 1;

        double rad = p.AngleDeg * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);

        for (int layer = 0; layer < Math.Max(1, p.Layers); layer++)
        {
            double z = p.StartZ + layer * p.LayerHeight;

            for (int i = 0; i < lines; i++)
            {
                double y = i * pitch;
                bool forward = i % 2 == 0;

                double xa = forward ? 0 : p.Length;
                double xb = forward ? p.Length : 0;

                pts.Add(Transform(xa, y, z, p, cos, sin));
                pts.Add(Transform(xb, y, z, p, cos, sin));
            }
        }

        return pts;
    }

    /// <summary>直线焊缝：从起点到终点，逐层抬升</summary>
    public static List<PathPoint> Line(PathParams p)
    {
        var pts = new List<PathPoint>();

        for (int layer = 0; layer < Math.Max(1, p.Layers); layer++)
        {
            double dz = layer * p.LayerHeight;

            pts.Add(new PathPoint(p.StartX, p.StartY, p.StartZ + dz));
            pts.Add(new PathPoint(p.EndX, p.EndY, p.EndZ + dz));
        }

        return pts;
    }

    /// <summary>局部坐标 → 旋转 + 平移</summary>
    private static PathPoint Transform(double x, double y, double z,
                                      PathParams p, double cos, double sin)
    {
        double rx = x * cos - y * sin;
        double ry = x * sin + y * cos;

        return new PathPoint(p.StartX + rx, p.StartY + ry, z);
    }

    // ------------------------------------------------------------------
    // CLSF 输出
    // ------------------------------------------------------------------
    /// <summary>
    /// 生成 CLSF（CLDATA）文件。
    ///
    /// 结构完全照 NX 自己导出的 .cls 写（参考 Document\CLSF\vs.cls）：
    ///   TOOL PATH / TLDATA / MSYS / PAINT / RAPID / FEDRAT / GOTO / END-OF-PATH
    /// 注意 FEDRAT 是「单位在前」：FEDRAT/MMPM,1000.0
    /// </summary>
    public static string WriteClsf(List<PathPoint> points, PathParams p, string filePath)
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;

        // --- 文件头 ---
        sb.AppendLine(string.Format(inv, "TOOL PATH/TRT_PATH,TOOL,{0}", p.ToolName));
        sb.AppendLine(string.Format(inv, "TLDATA/MILL,{0:F4},{1:F4},{2:F4},0.0000,0.0000",
            p.ToolDiameter, p.ToolCorner, p.ToolHeight));
        sb.AppendLine("MSYS/0.0000,0.0000,0.0000,1.0000000,0.0000000,0.0000000,0.0000000,1.0000000,0.0000000");
        sb.AppendLine(string.Format(inv,
            "$$ mode={0} length={1:F3} width={2:F3} pitch={3:F3} angle={4:F3} layers={5} layerHeight={6:F3} feed={7:F1} rpm={8:F0}",
            p.Mode == PathMode.Line ? "LINE" : "RASTER",
            p.Length, p.Width, p.Pitch, p.AngleDeg, p.Layers, p.LayerHeight, p.Feed, p.Rpm));

        sb.AppendLine("PAINT/PATH");
        sb.AppendLine("PAINT/SPEED,10");
        sb.AppendLine(string.Format(inv, "SPINDL/RPM,{0:F0},CLW", p.Rpm));

        if (points.Count == 0)
        {
            sb.AppendLine("PAINT/TOOL,NOMORE");
            sb.AppendLine("END-OF-PATH");
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(false));
            return filePath;
        }

        // --- 快速定位到起点上方，带刀轴矢量（NX 首行 GOTO 有 6 个字段）---
        PathPoint first = points[0];
        sb.AppendLine("PAINT/COLOR,186");
        sb.AppendLine("RAPID");
        sb.AppendLine(string.Format(inv, "GOTO/{0:F4},{1:F4},{2:F4},0.0000000,0.0000000,1.0000000",
            first.X, first.Y, first.Z + 10.0));

        // --- 切削段 ---
        sb.AppendLine("PAINT/COLOR,42");
        sb.AppendLine(string.Format(inv, "FEDRAT/MMPM,{0:F4}", p.Feed));

        foreach (PathPoint pt in points)
        {
            sb.AppendLine(string.Format(inv, "GOTO/{0:F4},{1:F4},{2:F4}", pt.X, pt.Y, pt.Z));
        }

        // --- 抬刀收尾 ---
        PathPoint last = points[points.Count - 1];
        sb.AppendLine("PAINT/COLOR,211");
        sb.AppendLine("RAPID");
        sb.AppendLine(string.Format(inv, "GOTO/{0:F4},{1:F4},{2:F4}", last.X, last.Y, last.Z + 10.0));

        sb.AppendLine("PAINT/SPEED,10");
        sb.AppendLine("PAINT/TOOL,NOMORE");
        sb.AppendLine("END-OF-PATH");

        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(false));
        return filePath;
    }

    /// <summary>
    /// CLSF 输出目录：项目根目录下的 TrtPath\yyyyMMdd\
    ///
    /// 不用程序运行目录（bin\Debug\net48\TrtPath）——那里清理重建时会被删掉，
    /// 而且藏得太深用户找不到。
    /// </summary>
    public static string DefaultFolder
    {
        get
        {
            string dir = Path.Combine(RootFolder(), "TrtPath", DateTime.Now.ToString("yyyyMMdd"));
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>
    /// 项目根目录。程序在 TRT\bin\Debug\net48\ 下运行，上溯 4 级即项目根（TRT1），
    /// 并用「是否存在 TRT 子目录」做校验，找不到就退回程序目录。
    /// </summary>
    private static string RootFolder()
    {
        try
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));

            for (int i = 0; i < 4 && dir?.Parent != null; i++)
                dir = dir.Parent;

            if (dir != null && Directory.Exists(Path.Combine(dir.FullName, "TRT")))
                return dir.FullName;
        }
        catch { }

        return AppDomain.CurrentDomain.BaseDirectory;
    }
}
