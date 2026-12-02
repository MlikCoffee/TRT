using System.Reflection;
using NXOpen;
using NXOpen.CAM;

namespace TRT;

/// <summary>
/// 从 NX 部件反向同步刀具到本地库。
///
/// 只读取，绝不修改 NX 数据：
///   对每把刀具创建对应的 builder（不 Commit），读出直径/圆角/刃长/总长，然后 Destroy。
///
/// 因为不同刀具（铣刀/钻头/丝锥/T 型刀…）的 builder 类型不同，
/// 这里用「逐个工厂方法尝试 + 反射读属性」的方式统一处理。
/// </summary>
internal static class ToolImporter
{
    public sealed class Result
    {
        public List<ToolDef> Tools = new();
        public int ReadFailed;
        public string? Error;
    }

    public static Result Import(CAMSetup setup, Action<string> log, Action<int, int>? progress = null)
    {
        var result = new Result();

        TaggedObject[] groups;
        try { groups = setup.CAMGroupCollection.ToArray(); }
        catch (Exception ex) { result.Error = "读取组集合失败: " + ex.Message; return result; }

        var tools = new List<NXOpen.CAM.Tool>();
        foreach (TaggedObject o in groups)
        {
            if (o is NXOpen.CAM.Tool t) tools.Add(t);
        }

        log($"部件里共 {groups.Length} 个组，其中刀具 {tools.Count} 把");
        if (tools.Count == 0) return result;

        int done = 0;
        foreach (NXOpen.CAM.Tool t in tools)
        {
            done++;
            ToolDef? def = ReadOne(setup, t, log);
            if (def != null) result.Tools.Add(def);
            else result.ReadFailed++;
            if (progress != null) progress(done, tools.Count);
        }

        log($"导入完成: 成功 {result.Tools.Count} 把，失败 {result.ReadFailed} 把");
        return result;
    }

    // ---------------- 单把刀具 ----------------
    private static ToolDef? ReadOne(CAMSetup setup, NXOpen.CAM.Tool tool, Action<string> log)
    {
        object? builder = null;
        try
        {
            builder = CreateAnyBuilder(setup, tool);
            if (builder == null)
            {
                log($"  [跳过] {tool.Name}: 无匹配的 builder");
                return null;
            }

            double dia = ReadDouble(builder, "TlDiameterBuilder");
            double cor = ReadDouble(builder, "TlCor1RadBuilder");
            double flute = ReadDouble(builder, "TlFluteLnBuilder");
            double height = ReadDouble(builder, "TlHeightBuilder");

            // 尺寸全为 0 视为读取失败
            if (dia <= 0 && flute <= 0 && height <= 0)
            {
                log($"  [跳过] {tool.Name}: 尺寸读取为 0");
                return null;
            }

            var def = new ToolDef
            {
                Name = tool.Name,
                Type = DetectType(builder, cor),
                Diameter = Math.Round(dia, 4),
                Corner = Math.Round(cor, 4),
                FluteLength = Math.Round(flute, 4),
                EffectiveLength = Math.Round(height, 4)
            };
            return def;
        }
        catch (Exception ex)
        {
            log($"  [跳过] {tool.Name}: {ex.Message}");
            return null;
        }
        finally
        {
            DestroyBuilder(builder);
        }
    }

    /// <summary>按刀具实际类型创建对应 builder（工厂方法逐个尝试）</summary>
    private static object? CreateAnyBuilder(CAMSetup setup, NXOpen.CAM.Tool tool)
    {
        NCGroupCollection col = setup.CAMGroupCollection;

        // 顺序有讲究：先试最常见的
        Func<object>[] factories =
        {
            () => col.CreateMillToolBuilder(tool),
            () => col.CreateDrillStdToolBuilder(tool),
            () => col.CreateDrillTapToolBuilder(tool),
            () => col.CreateDrillThreadMillToolBuilder(tool),
            () => col.CreateDrillSpotdrillToolBuilder(tool),
            () => col.CreateDrillCounterboreToolBuilder(tool),
            () => col.CreateDrillCtskToolBuilder(tool),
            () => col.CreateDrillReamerToolBuilder(tool),
            () => col.CreateDrillSpotfaceToolBuilder(tool),
            () => col.CreateDrillBoreToolBuilder(tool),
            () => col.CreateTToolBuilder(tool),
            () => col.CreateThreadToolBuilder(tool),
            () => col.CreateBarrelToolBuilder(tool),
            () => col.CreateMillFormToolBuilder(tool),
            () => col.CreateFormToolBuilder(tool),
            () => col.CreateGrooveToolBuilder(tool),
            () => col.CreateTurnToolBuilder(tool)
        };

        foreach (Func<object> f in factories)
        {
            try
            {
                object b = f();
                if (b != null) return b;
            }
            catch
            {
                // 类型不匹配，继续试下一个
            }
        }
        return null;
    }

    /// <summary>反射读继承型 double 属性的值，如 TlDiameterBuilder.Value</summary>
    private static double ReadDouble(object builder, string propName)
    {
        try
        {
            PropertyInfo? p = builder.GetType().GetProperty(propName);
            if (p == null) return 0;

            object? inner = p.GetValue(builder);
            if (inner == null) return 0;

            PropertyInfo? vp = inner.GetType().GetProperty("Value");
            if (vp == null) return 0;

            object? v = vp.GetValue(inner);
            if (v == null) return 0;

            double d = Convert.ToDouble(v);
            return double.IsNaN(d) || double.IsInfinity(d) ? 0 : d;
        }
        catch
        {
            return 0;
        }
    }

    private static void DestroyBuilder(object? builder)
    {
        if (builder == null) return;
        try
        {
            MethodInfo? m = builder.GetType().GetMethod("Destroy", Type.EmptyTypes);
            m?.Invoke(builder, null);
        }
        catch { }
    }

    /// <summary>根据 builder 类型和圆角判断刀具类型</summary>
    private static string DetectType(object builder, double corner)
    {
        string n = builder.GetType().Name;

        if (n.Contains("Tap")) return "丝锥";
        if (n.Contains("Thread")) return "丝锥";
        if (n.Contains("Drill") || n.Contains("Bore") || n.Contains("Reamer")) return "钻头";
        if (n.Contains("TTool")) return "T型刀";

        // 铣刀：看 CutterSubtype 是否球头
        try
        {
            PropertyInfo? sp = builder.GetType().GetProperty("CutterSubtype");
            if (sp != null)
            {
                object? sv = sp.GetValue(builder);
                if (sv != null && sv.ToString() == "MillBall") return "球头";
            }
        }
        catch { }

        return corner > 1e-6 ? "圆鼻" : "平底";
    }

    /// <summary>把导入结果合并进现有库（同名覆盖，新名追加）</summary>
    public static (int updated, int added) Merge(List<ToolDef> existing, List<ToolDef> imported)
    {
        int updated = 0, added = 0;

        foreach (ToolDef imp in imported)
        {
            ToolDef? hit = existing.Find(x =>
                string.Equals(x.Name, imp.Name, StringComparison.OrdinalIgnoreCase));

            if (hit == null)
            {
                existing.Add(imp.Clone());
                added++;
            }
            else
            {
                hit.Type = imp.Type;
                hit.Diameter = imp.Diameter;
                hit.Corner = imp.Corner;
                hit.FluteLength = imp.FluteLength;
                hit.EffectiveLength = imp.EffectiveLength;
                updated++;
            }
        }

        return (updated, added);
    }
}
