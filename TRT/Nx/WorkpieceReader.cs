using System.Collections;
using System.Reflection;
using NXOpen;
using NXOpen.CAM;

namespace TRT;

/// <summary>
/// 读取 NX 部件里已有的 WORKPIECE 信息（只读）：
///   · MCS 坐标（WORKPIECE 上级的 OrientGeometry → Mcs 的原点 / 轴向）
///   · 部件几何里的实体
///   · 毛坯（已有 / 自动块 / 未设置）
///   · 检查体
///
/// 用途：工序窗口打开时回填几何体页；以及 OnPart 写毛坯前判断
/// WORKPIECE 里是不是本来就有毛坯，避免把用户已有的毛坯覆盖成自动块。
/// </summary>
internal sealed class WorkpieceInfo
{
    public bool Found;
    public string WorkpieceName = "";

    public string McsName = "";
    public string McsText = "MCS：未读取";

    // MCS 数值（把 NX 捕捉点返回的绝对坐标换算为 MCS 坐标）
    public bool HasMcs;
    public double[] McsOrigin = new double[] { 0, 0, 0 };
    public double[] McsXAxis = new double[] { 1, 0, 0 };
    public double[] McsYAxis = new double[] { 0, 1, 0 };
    public double[] McsZAxis = new double[] { 0, 0, 1 };

    /// <summary>
    /// 绝对坐标 → MCS 坐标。
    /// NX 的 NXMatrix.Element 用 Xx/Xy/Xz 表示 X 轴、Yx/Yy/Yz 表示 Y 轴、Zx/Zy/Zz 表示 Z 轴，
    /// 原点是 Origin；所以局部坐标 = 各轴与 (p - Origin) 的点积。
    /// </summary>
    public double[] ToMcs(double x, double y, double z)
    {
        double dx = x - McsOrigin[0];
        double dy = y - McsOrigin[1];
        double dz = z - McsOrigin[2];
        return new[]
        {
            dx * McsXAxis[0] + dy * McsXAxis[1] + dz * McsXAxis[2],
            dx * McsYAxis[0] + dy * McsYAxis[1] + dz * McsYAxis[2],
            dx * McsZAxis[0] + dy * McsZAxis[1] + dz * McsZAxis[2]
        };
    }

    public readonly List<Body> Bodies = new();
    public Tag FirstBodyTag;
    public bool HasPart;
    public string BodyText = "未选择";

    public bool HasBlank;
    public string BlankKind = "";
    public int BlankObjectCount;
    public string BlankText = "未选择（无则自动块）";

    public bool HasCheck;
    public int CheckObjectCount;
    public string CheckText = "未选择";
}

internal static class WorkpieceReader
{
    public static WorkpieceInfo Read(Session session, CAMSetup setup, Action<string>? log = null)
    {
        var info = new WorkpieceInfo();

        NCGroup? wp = null;
        try
        {
            foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
            {
                if (o is NCGroup g && g.Name.IndexOf("WORKPIECE", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    wp = g;
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            log?.Invoke("  [警告] 查找 WORKPIECE 失败: " + ex.Message);
        }

        if (wp == null)
        {
            info.McsText = "MCS：未找到 WORKPIECE";
            return info;
        }

        info.Found = true;
        info.WorkpieceName = wp.Name;
        ReadMcs(setup, wp, info, log);

        MillGeomBuilder? builder = null;
        try
        {
            builder = setup.CAMGroupCollection.CreateMillGeomBuilder(wp);

            List<TaggedObject> partObjs = ReadObjects(builder.PartGeometry);
            foreach (TaggedObject o in partObjs)
            {
                if (o is Body b) info.Bodies.Add(b);
            }

            info.HasPart = info.Bodies.Count > 0;
            if (info.HasPart)
            {
                info.FirstBodyTag = info.Bodies[0].Tag;
                var names = new List<string>();
                foreach (Body b in info.Bodies)
                {
                    string nm = "";
                    try { nm = b.JournalIdentifier ?? ""; } catch { }
                    if (string.IsNullOrEmpty(nm)) nm = "实体#" + b.Tag;
                    names.Add(nm);
                }
                string shown = names.Count > 3
                    ? string.Join(", ", names.Take(3)) + $" 等 {names.Count} 个"
                    : string.Join(", ", names);
                info.BodyText = $"沿用 WORKPIECE（{shown}）";
            }

            GeometryGroup? blank = builder.BlankGeometry;
            info.HasBlank = HasExistingBlank(blank, out string blankKind, out int blankCount);
            info.BlankKind = blankKind;
            info.BlankObjectCount = blankCount;
            info.BlankText = info.HasBlank
                ? $"沿用 WORKPIECE 毛坯（{blankKind}）"
                : "未选择（无则自动块）";

            int checkCount = builder.CheckGeometry == null ? 0 : ReadObjects(builder.CheckGeometry).Count;
            info.CheckObjectCount = checkCount;
            info.HasCheck = checkCount > 0;
            info.CheckText = info.HasCheck
                ? $"沿用 WORKPIECE 检查体（{checkCount} 个对象）"
                : "未选择";
        }
        catch (Exception ex)
        {
            Exception actual = ex.InnerException ?? ex;
            log?.Invoke($"  [警告] 读取 WORKPIECE 几何失败: {actual.GetType().Name}: {actual.Message}");
        }
        finally
        {
            if (builder != null)
            {
                try { builder.Destroy(); } catch { }
            }
        }

        return info;
    }

    /// <summary>
    /// WORKPIECE 里是否已经有毛坯。
    /// 自动块没有几何对象（BlankGeometry 对象数为 0），所以必须看 BlankToggleValue；
    /// 手动几何体则看 GeometryList 里有没有对象。
    /// </summary>
    public static bool HasExistingBlank(GeometryGroup? blank, out string kind, out int objectCount)
    {
        kind = "";
        objectCount = 0;
        if (blank == null) return false;

        try { objectCount = ReadObjects(blank).Count; } catch { }
        kind = BlankKind(blank.BlankDefinitionType);
        // FromGeometry 但 GeometryList 里 0 个对象 = 空壳（NX 默认可能是这种状态），
        // 不能算已有毛坯；只有真选了毛坯几何体才算。
        if (objectCount > 0) return true;
        if (blank.BlankDefinitionType == GeometryGroup.BlankDefinitionTypes.FromGeometry)
            return false;

        // AutoBlock / 偏置 / IPW / 外接圆柱 / 部件轮廓 / 凸包：BlankDefinitionType 不是 FromGeometry
        // 就说明已经指定过虚拟毛坯。BlankToggleValue 只是“显示毛坯”的开关（TRT 新建后默认隐藏：
        // BlankToggleValue=false），不能因为隐藏了就当成没有毛坯，否则每次创建工序都会重新建一遍。
        return true;
    }

    private static void ReadMcs(CAMSetup setup, NCGroup wp, WorkpieceInfo info, Action<string>? log)
    {
        NCGroup? cur = null;
        try { cur = wp.GetParent(); } catch { }
        while (cur != null && cur is not OrientGeometry)
        {
            try { cur = cur.GetParent(); } catch { cur = null; }
        }

        if (cur is not OrientGeometry og)
        {
            info.McsText = "MCS：未找到（WORKPIECE 上级不是 MCS）";
            return;
        }

        string name = string.IsNullOrEmpty(og.Name) ? "MCS" : og.Name;
        info.McsName = name;
        info.McsText = $"{name}  原点(0,0,0)  X(1,0,0) Y(0,1,0) Z(0,0,1)";

        MillOrientGeomBuilder? builder = null;
        try
        {
            builder = setup.CAMGroupCollection.CreateMillOrientGeomBuilder(og);
            CartesianCoordinateSystem? mcs = builder.Mcs;
            if (mcs != null)
            {
                Point3d o = mcs.Origin;
                Matrix3x3 m = mcs.Orientation.Element;
                info.HasMcs = true;
                info.McsOrigin = new[] { o.X, o.Y, o.Z };
                info.McsXAxis = new[] { m.Xx, m.Xy, m.Xz };
                info.McsYAxis = new[] { m.Yx, m.Yy, m.Yz };
                info.McsZAxis = new[] { m.Zx, m.Zy, m.Zz };
                info.McsText =
                    $"{name}  原点({F(o.X)},{F(o.Y)},{F(o.Z)})  " +
                    $"X({F(m.Xx)},{F(m.Xy)},{F(m.Xz)}) Y({F(m.Yx)},{F(m.Yy)},{F(m.Yz)}) Z({F(m.Zx)},{F(m.Zy)},{F(m.Zz)})";
            }
        }
        catch (Exception ex)
        {
            log?.Invoke("  [警告] 读取 MCS 失败: " + ex.Message);
        }
        finally
        {
            if (builder != null)
            {
                try { builder.Destroy(); } catch { }
            }
        }
    }

    private static List<TaggedObject> ReadObjects(Geometry? geo)
    {
        var result = new List<TaggedObject>();
        if (geo == null) return result;

        try
        {
            try
            {
                geo.GetType().GetMethod("InitializeData", new[] { typeof(bool) })
                   ?.Invoke(geo, new object[] { false });
            }
            catch { }

            object? list = geo.GeometryList;
            object? contents = list?.GetType().GetMethod("GetContents", Type.EmptyTypes)
                                   ?.Invoke(list, null);
            if (contents is not Array sets) return result;

            foreach (object? set in sets)
            {
                if (set == null) continue;
                object? col = set.GetType().GetProperty("ScCollector")?.GetValue(set);
                object? objs = col?.GetType().GetMethod("GetObjects", Type.EmptyTypes)
                                  ?.Invoke(col, null);
                if (objs is not IEnumerable en) continue;

                foreach (object? o in en)
                {
                    if (o is TaggedObject t) result.Add(t);
                }
            }
        }
        catch { }

        return result;
    }

    private static string BlankKind(GeometryGroup.BlankDefinitionTypes def) => def switch
    {
        GeometryGroup.BlankDefinitionTypes.FromGeometry => "几何体",
        GeometryGroup.BlankDefinitionTypes.OffsetFromPart => "部件偏置",
        GeometryGroup.BlankDefinitionTypes.AutoBlock => "自动块",
        GeometryGroup.BlankDefinitionTypes.Ipw => "IPW",
        GeometryGroup.BlankDefinitionTypes.BoundingCylinder => "外接圆柱",
        GeometryGroup.BlankDefinitionTypes.PartOutline => "部件轮廓",
        GeometryGroup.BlankDefinitionTypes.PartConvexHull => "凸包",
        _ => def.ToString()
    };

    private static string F(double v) => Math.Abs(v) < 1e-9 ? "0" : v.ToString("0.###");
}
