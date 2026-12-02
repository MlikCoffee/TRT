using System.Reflection;

namespace TRT;

/// <summary>反射转储 NXOpen 某个类型的成员，用来确认 API 签名</summary>
internal static class ApiDump
{
    public static void Run(string typeName)
    {
        // NXOpen 的类型分散在多个程序集里
        var asms = new List<Assembly> { typeof(NXOpen.Session).Assembly };
        foreach (string n in new[] { "NXOpenUI", "NXOpen.UF", "NXOpen.Utilities" })
        {
            try { asms.Add(Assembly.Load(n)); } catch { }
        }

        Type? t = null;
        foreach (Assembly a in asms)
        {
            t = a.GetType(typeName);
            if (t != null) break;
        }

        if (t == null)
        {
            Console.WriteLine($"未找到类型: {typeName}");
            Console.WriteLine("--- 候选 ---");
            foreach (Assembly a in asms)
            {
                Type[] types;
                try { types = a.GetTypes(); } catch { continue; }
                foreach (Type x in types)
                {
                    if (x.Name.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) >= 0)
                        Console.WriteLine("  " + x.FullName);
                }
            }
            return;
        }

        Console.WriteLine($"=== {t.FullName} ===");
        Console.WriteLine($"基类: {t.BaseType?.FullName}");
        Console.WriteLine();

        // 继承链
        Console.Write("继承链: ");
        var chain = new List<string>();
        for (Type? p = t; p != null && p != typeof(object); p = p.BaseType) chain.Insert(0, p.Name);
        Console.WriteLine(string.Join(" -> ", chain));
        Console.WriteLine();

        Console.WriteLine("--- 构造函数 ---");
        foreach (var c in t.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
            Console.WriteLine($"  ctor({Params(c.GetParameters())})");

        Console.WriteLine("--- 本类方法 ---");
        foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            Console.WriteLine($"  {m.Name}({Params(m.GetParameters())})");

        Console.WriteLine("--- 全部公开属性（含继承）---");
        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0) continue;
            Console.WriteLine($"  {p.Name} : {p.PropertyType.Name}");
        }

        if (t.IsEnum)
        {
            Console.WriteLine("--- 枚举值 ---");
            foreach (string name in Enum.GetNames(t))
            {
                object v = Enum.Parse(t, name);
                Console.WriteLine($"  {name} = {Convert.ToInt64(v)}");
            }
        }

        // 常量类（如 UFConstants）：打印 public const / static readonly 字段
        var fields = t.GetFields(BindingFlags.Public | BindingFlags.Static);
        if (fields.Length > 0)
        {
            Console.WriteLine("--- 静态字段/常量 ---");
            foreach (var f in fields)
            {
                object? v = null;
                try { v = f.GetValue(null); } catch { }
                Console.WriteLine($"  {f.Name} = {v}");
            }
        }
    }

    private static string Params(ParameterInfo[] ps)
    {
        var parts = new List<string>();
        foreach (var p in ps)
        {
            string s = p.ParameterType.Name + " " + p.Name;
            if (p.ParameterType.IsByRef) s = p.ParameterType.GetElementType()?.Name + "& " + p.Name;
            if (p.IsOptional) s += " = default";
            parts.Add(s);
        }
        return string.Join(", ", parts);
    }
}
