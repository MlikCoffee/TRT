using System;
using NXOpen;
using NXOpen.CAM;

namespace TRT;

/// <summary>
/// 崩溃定位实验器（配合 --test-exp 使用）。
///
/// 在当前部件上执行指定步骤，然后保存 + 关闭部件，
/// 观察 NX 是否弹出「内存访问违例」。
///
/// 用法：
///   TRT.exe --test-exp none        只保存+关闭（基线）
///   TRT.exe --test-exp tool        只建刀 → 保存+关闭
///   TRT.exe --test-exp geom        只赋几何 → 保存+关闭
///   TRT.exe --test-exp op-nogen    建刀+建工序，不生成刀路 → 保存+关闭
///   TRT.exe --test-exp full        全流程 → 保存+关闭
/// </summary>
internal static class ExpTest
{
    public static void Run(string step, string? partPath)
    {
        NxRemoting.Connect(NxRemoting.DefaultPort, Console.WriteLine);
        Session s = NxRemoting.Session!;

        Part? w;
        if (!string.IsNullOrWhiteSpace(partPath))
        {
            w = OpenOrGet(s, partPath);
            try { s.Parts.SetWork(w); } catch { }
            Console.WriteLine("已打开: " + w.Name);
        }
        else
        {
            w = s.Parts.Work;
        }

        if (w == null) { Console.WriteLine("没有打开的部件"); return; }

        CAMSetup? setup = w.CAMSetup;
        Console.WriteLine($"部件: {w.Name}   有CAM: {setup != null}   工序数: {CountOps(setup)}");

        Tag bodyTag = FindFirstBody(w);
        Console.WriteLine($"首个实体 tag: {Convert.ToInt32(bodyTag)}");

        if (setup != null)
        {
            switch (step.ToLowerInvariant())
            {
                case "none":
                    Console.WriteLine("[实验] 不做任何操作（基线）");
                    break;

                case "tool":
                    Console.WriteLine("[实验] 只建刀");
                    ToolResolver.Resolve(setup, "D8", ToolResolver.FindDefinition("D8"), Console.WriteLine);
                    break;

                case "geom":
                    Console.WriteLine("[实验] 只赋几何，不建工序（mode0 原实现）");
                    DoOp(s, w, setup, bodyTag, stopGeom: true, skipGen: true, opName: "EXP_GEOM");
                    break;

                case "geom1":
                    Console.WriteLine("[实验] 只赋几何（mode1 模板传 null）");
                    DoOp(s, w, setup, bodyTag, stopGeom: true, skipGen: true, opName: "EXP_GEOM1");
                    break;

                case "geom2":
                    Console.WriteLine("[实验] 只赋几何（mode2 不 Destroy builder）");
                    DoOp(s, w, setup, bodyTag, stopGeom: true, skipGen: true, opName: "EXP_GEOM2");
                    break;

                case "op-nogen":
                    Console.WriteLine("[实验] 建刀+建工序，跳过生成刀路");
                    DoOp(s, w, setup, bodyTag, stopGeom: false, skipGen: true, opName: "EXP_NOGEN");
                    break;

                case "full":
                    Console.WriteLine("[实验] 全流程（含生成刀路）");
                    DoOp(s, w, setup, bodyTag, stopGeom: false, skipGen: false, opName: "EXP_FULL");
                    break;

                default:
                    Console.WriteLine("未知步骤: " + step);
                    return;
            }
        }

        SaveAndClose(s);
    }

    private static Part OpenOrGet(Session s, string path)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        try
        {
            foreach (TaggedObject o in s.Parts.ToArray())
                if (o is Part p && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return p;
        }
        catch { }

        return (Part)s.Parts.OpenBaseDisplay(path, out _);
    }

    private static void DoOp(Session s, Part w, CAMSetup setup, Tag bodyTag,
                             bool stopGeom, bool skipGen, string opName)
    {
        var st = new ToolpathSettings
        {
            OperationName = opName,
            OperationType = "型腔铣",
            CutPattern = "跟随部件",
            StepoverType = "恒定",
            Stepover = 3.5m,
            StockSide = 0.35m,
            StockFloor = 0.15m,
            CutDepthType = "恒定",
            DepthPerCut = 2.5m,
            FeedRate = 1234m,
            SpindleRpm = 5678m
        };

        OpCreate.OnPart(s, w, "mill_contour", "CAVITY_MILL", opName, "D8", st, bodyTag,
                        Console.WriteLine, stopGeom, skipGen);
    }

    private static int CountOps(CAMSetup? setup)
    {
        if (setup == null) return 0;
        try { return setup.CAMOperationCollection.ToArray().Length; } catch { return -1; }
    }

    private static Tag FindFirstBody(Part w)
    {
        try
        {
            foreach (TaggedObject o in w.Bodies.ToArray()) return o.Tag;
        }
        catch (Exception ex) { Console.WriteLine("找实体失败: " + ex.Message); }
        return default;
    }

    private static void SaveAndClose(Session s)
    {
        Console.WriteLine("=== 保存 ===");
        try
        {
            bool modified;
            PartSaveStatus status;
            s.Parts.SaveAll(out modified, out status);
            Console.WriteLine($"  SaveAll 完成  已修改={modified}  状态={status}");
        }
        catch (Exception ex)
        {
            Console.WriteLine("  [失败] 保存: " + ex.GetType().Name + " " + ex.Message);
        }

        Console.WriteLine("=== 关闭部件 ===");
        try
        {
            s.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
            Console.WriteLine("  CloseAll 完成");
        }
        catch (Exception ex)
        {
            Console.WriteLine("  [失败] 关闭: " + ex.GetType().Name + " " + ex.Message);
        }
    }
}
