using System.Globalization;
using System.IO;
using System.Text;

namespace TRT;

/// <summary>
/// 刀具库：制表符分隔的文本文件，可用 Excel / 记事本直接编辑。
///
/// 位置：exe 同级 ToolLib\tools.tsv
/// 格式：名称⇥类型⇥直径⇥圆角⇥刃长⇥有效长⇥备注
/// 空行和 # 开头的行会被忽略。
/// </summary>
internal static class ToolLibrary
{
    private static readonly object Gate = new();

    public static string Folder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ToolLib");
    public static string FilePath => Path.Combine(Folder, "tools.tsv");

    /// <summary>读取刀具库；文件不存在时返回内置默认库</summary>
    public static List<ToolDef> Load()
    {
        var list = new List<ToolDef>();
        try
        {
            if (!File.Exists(FilePath))
            {
                list = Defaults();
                Save(list);
                return list;
            }

            lock (Gate)
            {
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;

                    string[] p = raw.Split('\t');
                    var t = new ToolDef
                    {
                        Name = Get(p, 0),
                        Type = Get(p, 1),
                        Diameter = Num(Get(p, 2), 6.0),
                        Corner = Num(Get(p, 3), 0.0),
                        FluteLength = Num(Get(p, 4), 20.0),
                        EffectiveLength = Num(Get(p, 5), 40.0),
                        Note = Get(p, 6)
                    };
                    if (t.Name.Length > 0) list.Add(t);
                }
            }
        }
        catch
        {
            // 读失败就退回默认库
            if (list.Count == 0) list = Defaults();
        }

        return list;
    }

    /// <summary>保存刀具库</summary>
    public static bool Save(IEnumerable<ToolDef> tools)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);

                var sb = new StringBuilder();
                sb.AppendLine("# TRT 刀具库 —— 制表符分隔，可用 Excel 打开编辑");
                sb.AppendLine("# 名称\t类型\t直径\t圆角\t刃长\t有效长\t备注");
                foreach (ToolDef t in tools)
                {
                    sb.Append(t.Name).Append('\t')
                      .Append(t.Type).Append('\t')
                      .Append(Fmt(t.Diameter)).Append('\t')
                      .Append(Fmt(t.Corner)).Append('\t')
                      .Append(Fmt(t.FluteLength)).Append('\t')
                      .Append(Fmt(t.EffectiveLength)).Append('\t')
                      .Append(t.Note)
                      .AppendLine();
                }

                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true));
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string Get(string[] p, int i) => i < p.Length ? p[i].Trim() : "";

    private static double Num(string s, double fallback)
    {
        double v;
        return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : fallback;
    }

    private static string Fmt(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>内置默认刀具（按你模板里常见的规格预置）</summary>
    internal static List<ToolDef> Defaults() => new()
    {
        new ToolDef { Name = "D63R0.8",  Type = "圆鼻", Diameter = 63,  Corner = 0.8, FluteLength = 40, EffectiveLength = 80, Note = "粗加工光面" },
        new ToolDef { Name = "D50R5",    Type = "圆鼻", Diameter = 50,  Corner = 5.0, FluteLength = 40, EffectiveLength = 80, Note = "粗加工" },
        new ToolDef { Name = "D21R0.8",  Type = "圆鼻", Diameter = 21,  Corner = 0.8, FluteLength = 30, EffectiveLength = 60, Note = "半精加工" },
        new ToolDef { Name = "D8",       Type = "平底", Diameter = 8,   Corner = 0.0, FluteLength = 20, EffectiveLength = 40, Note = "精加工" },
        new ToolDef { Name = "D6",       Type = "平底", Diameter = 6,   Corner = 0.0, FluteLength = 18, EffectiveLength = 36, Note = "" },
        new ToolDef { Name = "D4",       Type = "平底", Diameter = 4,   Corner = 0.0, FluteLength = 12, EffectiveLength = 30, Note = "" },
        new ToolDef { Name = "D2R1",     Type = "球头", Diameter = 2,   Corner = 1.0, FluteLength = 6,  EffectiveLength = 20, Note = "清角" }
    };
}
