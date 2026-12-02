using System.Reflection;
using NXOpen;
using NXOpen.CAM;

namespace TRT;

/// <summary>
/// 把 NX 部件里的 CAM 设置转储成文本：工序名、类型、关键参数。
///
/// 用反射读取属性，避免猜属性名导致编译失败。
/// </summary>
internal static class CamDump
{
    /// <summary>属性名里包含这些关键字的才打印（其余跳过，避免刷屏）</summary>
    private static readonly string[] KeyWords =
    {
        "Name", "Subtype", "Type", "Description", "Tool", "Method", "Geometry",
        "Stepover", "Step", "Depth", "Cut", "Feed", "Speed", "Spindle",
        "Stock", "Tolerance", "Direction", "Mode", "Pattern", "Level",
        "Drive", "Containment", "Clearance", "Safe", "Retract"
    };

    public static void Run(string prtPath, bool closeAfter)
    {
        Session session = Session.GetSession();

        Console.WriteLine($"打开部件: {prtPath}");
        PartLoadStatus? status = null;
        Part part = (Part)session.Parts.OpenBaseDisplay(prtPath, out status);

        if (status != null && status.NumberUnloadedParts > 0)
            Console.WriteLine($"  [加载] 有 {status.NumberUnloadedParts} 个部件未加载");

        Console.WriteLine();
        Console.WriteLine($"部件: {part.Name}");
        Console.WriteLine();

        CAMSetup? setup = part.CAMSetup;
        if (setup == null)
        {
            Console.WriteLine("[结果] 这个部件没有 CAM 设置");
        }
        else
        {
            int opIndex = 0;
            foreach (object item in setup.CAMOperationCollection)
            {
                opIndex++;
                if (item is not NXOpen.CAM.Operation op) continue;

                Console.WriteLine($"===== 工序 {opIndex}: {op.Name} =====");
                Console.WriteLine($"  类: {op.GetType().FullName}");
                DumpProps(op, "    ");
                Console.WriteLine();
            }

            if (opIndex == 0)
                Console.WriteLine("[结果] CAM 设置里没有工序");

            // 顺带看看程序组
            Console.WriteLine("===== 程序组 / 方法 =====");
            try
            {
                foreach (object g in setup.CAMGroupCollection)
                {
                    if (g is NXOpen.CAM.NCGroup nc)
                        Console.WriteLine($"  [{nc.GetType().Name}] {nc.Name}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("  (读取组失败: " + ex.Message + ")");
            }
        }

        if (closeAfter)
        {
            Console.WriteLine();
            Console.WriteLine("关闭部件（不保存）...");
            part.Close(BasePart.CloseWholeTree.False, BasePart.CloseModified.CloseModified, null);
        }
    }

    private static void DumpProps(object obj, string indent)
    {
        Type t = obj.GetType();
        int shown = 0;

        foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0) continue;

            bool key = false;
            foreach (string k in KeyWords)
            {
                if (p.Name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) { key = true; break; }
            }
            if (!key) continue;

            string val;
            try
            {
                object? v = p.GetValue(obj);
                if (v == null) continue;
                val = v.ToString() ?? "";
                if (val.Length == 0) continue;
                if (val.Length > 100) val = val.Substring(0, 100) + "...";
            }
            catch
            {
                continue; // 某些属性在未初始化时会抛异常，跳过
            }

            Console.WriteLine($"{indent}{p.Name} = {val}");
            shown++;
            if (shown >= 25) { Console.WriteLine(indent + "..."); break; }
        }
    }
}
