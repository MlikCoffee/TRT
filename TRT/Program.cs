using System.Diagnostics;
using System.Globalization;
using System.Windows.Forms;
using NXOpen;
using NXOpen.CAM;

namespace TRT;

class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // 命令行调试模式
        if (args.Length >= 2 && args[0].Equals("--api", StringComparison.OrdinalIgnoreCase))
        {
            ApiDump.Run(args[1]);
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--dump", StringComparison.OrdinalIgnoreCase))
        {
            bool close = args.Any(a => a.Equals("--close", StringComparison.OrdinalIgnoreCase));
            CamDump.Run(args[1], close);
            return;
        }

        // 测试：从部件导入刀具
        if (args.Length >= 2 && args[0].Equals("--test-import", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                NxRemoting.Connect(NxRemoting.DefaultPort, _ => { });
                var s = NxRemoting.Session!;

                Part? w;
                if (!args[1].StartsWith("--"))
                {
                    w = OpenOrGet(s, args[1].Trim('"'));
                    Console.WriteLine("已打开: " + w.Name);
                    try { s.Parts.SetWork(w); } catch { }
                }
                else w = s.Parts.Work;

                if (w == null) { Console.WriteLine("没有打开部件"); return; }
                var setup = w.CAMSetup;
                if (setup == null) { Console.WriteLine("不是加工部件"); return; }

                var res = ToolImporter.Import(setup, Console.WriteLine);
                Console.WriteLine();
                Console.WriteLine("--- 前 20 把 ---");
                int n = 0;
                foreach (ToolDef t in res.Tools)
                {
                    if (++n > 20) break;
                    Console.WriteLine($"  {t.Name,-20} {t.Type}  D{t.Diameter} R{t.Corner} 刃{t.FluteLength} 长{t.EffectiveLength}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message);
            }
            return;
        }

        // 测试：用 UFCutter.Create 建刀具，批量试组合
        if (args.Any(a => a.Equals("--test-ufcreate", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                NxRemoting.Connect(NxRemoting.DefaultPort, _ => { });
                var s = NxRemoting.Session!;
                var uf = NxRemoting.Uf!;

                Part? w;
                if (args.Length >= 2 && !args[1].StartsWith("--"))
                {
                    w = (Part)s.Parts.OpenBaseDisplay(args[1].Trim('"'), out _);
                    Console.WriteLine("已打开: " + w.Name);
                    try { s.Parts.SetWork(w); } catch { }
                }
                else
                {
                    w = s.Parts.Work;
                }

                if (w == null) { Console.WriteLine("没有打开部件"); return; }

                Console.WriteLine("部件: " + w.Name);

                // 先看已有刀具的真实 type/subtype 数字
                var setup = w.CAMSetup;
                if (setup != null)
                {
                    foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
                    {
                        if (o is NXOpen.CAM.Tool t)
                        {
                            int ty = -1, st = -1;
                            try { uf.Cutter.AskTypeAndSubtype(t.Tag, out ty, out st); } catch { }
                            Console.WriteLine($"  已有刀具 {t.Name}: type={ty} subtype={st}");
                        }
                    }
                }

                Console.WriteLine();
                string[] types = { "mill_planar", "mill", "MILL", "mill_contour", "mill_multi_axis" };
                string[] subs = { "MILL", "BALL_MILL", "mill_tool", "END_MILL", "5_PARAM_MILL" };

                foreach (string ty in types)
                {
                    foreach (string sb in subs)
                    {
                        try
                        {
                            Tag tg;
                            uf.Cutter.Create(ty, sb, out tg);
                            Console.WriteLine($"OK    UFCutter.Create(\"{ty}\", \"{sb}\") -> tag {tg}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"FAIL  UFCutter.Create(\"{ty}\", \"{sb}\") -> {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message);
            }
            return;
        }

        // 测试：试探 CreateTool 的 type/subtype 组合
        if (args.Length >= 3 && args[0].Equals("--test-create", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                NxRemoting.Connect(NxRemoting.DefaultPort, _ => { });
                var s = NxRemoting.Session!;

                // 可选：先打开指定部件，再取它的 CAMSetup
                Part? w;
                if (args.Length >= 5 && !string.IsNullOrWhiteSpace(args[4]))
                {
                    string path = args[4].Trim('"');
                    w = (Part)s.Parts.OpenBaseDisplay(path, out _);
                    Console.WriteLine("已打开: " + w.Name);
                    try { s.Parts.SetWork(w); } catch { }
                }
                else
                {
                    w = s.Parts.Work;
                }

                if (w == null) { Console.WriteLine("没有打开部件"); return; }

                var setup = w.CAMSetup;
                if (setup == null) { Console.WriteLine("不是加工部件: " + w.Name); return; }

                string typeName = args[1];
                string subtypeName = args[2];
                string parentName = args.Length >= 4 ? args[3] : "";

                // 解析父组（空表示传 null）
                NCGroup? parent = null;
                if (parentName.Length > 0)
                {
                    foreach (TaggedObject o in setup.CAMGroupCollection.ToArray())
                    {
                        if (o is NCGroup g && string.Equals(g.Name, parentName, StringComparison.OrdinalIgnoreCase))
                        {
                            parent = g;
                            break;
                        }
                    }
                    Console.WriteLine($"父组: {parentName} -> {(parent == null ? "未找到" : "已找到")}");
                }

                // 两种命名方式都试
                foreach (bool useDefault in new[] { true, false })
                {
                    string mode = useDefault ? "默认名" : "指定名";
                    try
                    {
                        var tool = setup.CAMGroupCollection.CreateTool(
                            parent!, typeName, subtypeName,
                            useDefault
                                ? NXOpen.CAM.NCGroupCollection.UseDefaultName.True
                                : NXOpen.CAM.NCGroupCollection.UseDefaultName.False,
                            useDefault ? "" : ("TRT_" + subtypeName));

                        Console.WriteLine($"OK    {typeName}/{subtypeName} parent={parentName} {mode} -> {tool.Name}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"FAIL  {typeName}/{subtypeName} parent={parentName} {mode} -> {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message);
            }
            return;
        }

        // 测试：列出所有 CAM 组（可指定部件路径）
        if (args.Any(a => a.Equals("--test-groups", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                NxRemoting.Connect(NxRemoting.DefaultPort, _ => { });
                var s = NxRemoting.Session!;

                Part? w;
                string? path = args.Length >= 2 && !args[1].StartsWith("--") ? args[1] : null;
                if (path != null)
                {
                    w = (Part)s.Parts.OpenBaseDisplay(path, out _);
                    Console.WriteLine("已打开: " + path);
                }
                else
                {
                    w = s.Parts.Work;
                }

                if (w == null) { Console.WriteLine("没有打开部件"); return; }
                var setup = w.CAMSetup;
                if (setup == null) { Console.WriteLine("不是加工部件"); return; }

                TaggedObject[] groups = setup.CAMGroupCollection.ToArray();
                Console.WriteLine($"部件: {w.Name}   组总数: {groups.Length}");
                Console.WriteLine("--- 全部组 ---");
                foreach (TaggedObject o in groups)
                {
                    if (o is NXOpen.CAM.Tool t)
                    {
                        string proto = "?";
                        try { proto = t.Prototype?.ToString() ?? "(null)"; } catch { }
                        string jid = "?";
                        try { jid = t.JournalIdentifier ?? ""; } catch { }
                        Console.WriteLine($"  [Tool] {t.Name}   icon={t.IconName}   proto={proto}   jid={jid}");
                    }
                    else if (o is NCGroup g)
                    {
                        Console.WriteLine($"  [{g.GetType().Name}] {g.Name}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message);
            }
            return;
        }

        // 测试：按刀具库在 NX 里创建刀具
        if (args.Length >= 2 && args[0].Equals("--test-tool", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                NxRemoting.Connect(NxRemoting.DefaultPort, Console.WriteLine);
                var s = NxRemoting.Session!;
                Part? w = s.Parts.Work;
                if (w == null) { Console.WriteLine("没有打开部件"); return; }

                var setup = w.CAMSetup;
                if (setup == null) { Console.WriteLine("不是加工部件"); return; }

                string name = args[1];
                ToolDef? def = ToolResolver.FindDefinition(name);
                Console.WriteLine($"刀具库定义: {(def == null ? "(未找到)" : def.ToString())}");

                var tool = ToolResolver.Resolve(setup, name, def, Console.WriteLine);
                Console.WriteLine(tool == null ? ">>> 失败" : ">>> 成功，刀具: " + tool.Name);
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message);
            }
            return;
        }

        // 实验：执行某步骤后保存+关闭，用于定位崩溃
        if (args.Length >= 2 && args[0].Equals("--test-exp", StringComparison.OrdinalIgnoreCase))
        {
            try { ExpTest.Run(args[1], args.Length >= 3 ? args[2] : null); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 生产 v1 端到端验收（对测试副本：建工序→快照→生成→保存重开→再生成）
        if (args.Length >= 2 && args[0].Equals("--test-v1", StringComparison.OrdinalIgnoreCase))
        {
            try { V1Test.Run(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 生产 v1.5 端到端验收（对测试副本：安全移动/进退刀、保存重开再生成、v1 兼容、5 种进退刀）
        if (args.Length >= 2 && args[0].Equals("--test-v15", StringComparison.OrdinalIgnoreCase))
        {
            try { V15Test.Run(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 生产 v3（NX 风格进退刀）端到端验收（对测试副本：新属性/默认长度/保存重开/6 种进退刀覆盖）
        if (args.Length >= 2 && args[0].Equals("--test-v3", StringComparison.OrdinalIgnoreCase))
        {
            try { V3Test.Run(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 原生模板非切削接入验收（平面铣/型腔铣/等高；设置读回 + 保存重开）
        if (args.Length >= 2 && args[0].Equals("--test-native-nc", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeNcTest.Run(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 文本框简单浮点计算自测（--test-calc）
        if (args.Any(a => a.Equals("--test-calc", StringComparison.OrdinalIgnoreCase)))
        {
            var cases = new (string expr, double expect)[]
            {
                ("10+2.5*2", 15), ("(10+2)*3", 36), ("7/2", 3.5), ("-1.5+2", 0.5),
                ("1+2*3-4/2", 5), ("0.1+0.2", 0.3), ("100-(20+30)", 50), ("2*-3", -6)
            };
            bool ok = true;
            foreach (var c in cases)
            {
                bool parsed = CalcInput.TryEval(c.expr, out double v);
                double rounded = Math.Round(v, 3, MidpointRounding.AwayFromZero);
                bool pass = parsed && Math.Abs(rounded - c.expect) < 1e-9;
                if (!pass) ok = false;
                Console.WriteLine($"  {c.expr} = {rounded.ToString("0.###", CultureInfo.InvariantCulture)} (expect {c.expect}) {(pass ? "OK" : "FAIL")}");
            }
            foreach (var bad in new[] { "TRT_OP", "10+", "1/0", "abc+1", "(1+2", "" })
            {
                bool parsed = CalcInput.TryEval(bad, out _);
                if (parsed) ok = false;
                Console.WriteLine($"  bad '{bad}' parsed={parsed} {(parsed ? "FAIL" : "OK")}");
            }
            Console.WriteLine("RESULT: " + (ok ? "PASS" : "FAIL"));
            return;
        }

        // 分层探针：绝对模式只切一层 + 平面铣顶面/底面分层（--probe-layers <副本.prt>）
        if (args.Length >= 2 && args[0].Equals("--probe-layers", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeNcTest.ProbeLayers(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 增量 Z 终止 + 上下分层探针（--probe-zterm <副本.prt>）
        if (args.Length >= 2 && args[0].Equals("--probe-zterm", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeNcTest.ProbeZTerm(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 径向分层 / 附加刀路探针（--probe-radial <副本.prt>）
        if (args.Length >= 2 && args[0].Equals("--probe-radial", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeNcTest.ProbeRadial(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 径向分层 / 附加刀路 —— 生产路径验证（--probe-radial-prod <副本.prt>）
        if (args.Length >= 2 && args[0].Equals("--probe-radial-prod", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeNcTest.ProbeRadialProd(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 修改已有原生工序非切削参数探针（--probe-edit-existing <副本.prt>）
        if (args.Length >= 2 && args[0].Equals("--probe-edit-existing", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeNcTest.ProbeEditExisting(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 刀具侧探针：平面铣边界读回 + 全功能加工轨迹偏移（--probe-toolside <副本.prt>）
        if (args.Length >= 2 && args[0].Equals("--probe-toolside", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeNcTest.ProbeToolSide(args[1]); }
            catch (Exception ex) { Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message); }
            return;
        }

        // 测试：生成自定义刀轨 CLSF 并导入 NX
        if (args.Any(a => a.Equals("--test-clsf", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                NxRemoting.Connect(NxRemoting.DefaultPort, Console.WriteLine);
                var s = NxRemoting.Session!;
                var uf = NxRemoting.Uf!;

                Part? w = s.Parts.Work;
                if (w == null) { Console.WriteLine("没有打开部件"); return; }
                Console.WriteLine($"部件: {w.Name}");

                var p = new PathParams
                {
                    Mode = PathMode.Raster,
                    StartX = 0,
                    StartY = 0,
                    StartZ = 0,
                    Length = 200,
                    Width = 150,
                    Pitch = 3,
                    AngleDeg = 0,
                    Layers = 2,
                    LayerHeight = 1.0,
                    Feed = 800,
                    Rpm = 1500
                };

                Console.WriteLine("参数: " + p);

                var pts = CustomPath.Generate(p);
                Console.WriteLine($"生成点位: {pts.Count} 个");
                for (int i = 0; i < Math.Min(4, pts.Count); i++)
                    Console.WriteLine("  " + pts[i]);

                string file = System.IO.Path.Combine(CustomPath.DefaultFolder, "test.clsf");
                CustomPath.WriteClsf(pts, p, file);
                Console.WriteLine($"CLSF 已写: {file}  ({new System.IO.FileInfo(file).Length} 字节)");

                // 导入前先数一下现有 CAM 对象
                var setup = w.CAMSetup;
                int before = setup == null ? 0 : setup.CAMGroupCollection.ToArray().Length;
                Console.WriteLine($"导入前组数: {before}");

                try
                {
                    uf.Clsf.Import(w.Tag, file);
                    Console.WriteLine(">>> CLSF 导入调用成功");
                }
                catch (Exception ex)
                {
                    Console.WriteLine(">>> CLSF 导入失败: " + ex.GetType().Name + " " + ex.Message);
                    if (ex.InnerException != null)
                        Console.WriteLine("    内层: " + ex.InnerException.Message);
                }

                // 导入后再数
                setup = w.CAMSetup;
                if (setup != null)
                {
                    TaggedObject[] after = setup.CAMGroupCollection.ToArray();
                    Console.WriteLine($"导入后组数: {after.Length}");

                    foreach (TaggedObject o in after)
                    {
                        if (o is NCGroup g && g.Name.IndexOf("CLSF", StringComparison.OrdinalIgnoreCase) >= 0)
                            Console.WriteLine($"  发现 CLSF 对象: {g.Name} ({g.GetType().Name})");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> 异常: " + ex.GetType().Name + " " + ex.Message);
            }
            return;
        }

        if (args.Any(a => a.Equals("--test-connect", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                NxRemoting.Connect(NxRemoting.DefaultPort, Console.WriteLine);
                var s = NxRemoting.Session!;
                Console.WriteLine("NX 版本 : " + s.GetEnvironmentVariableValue("UGII_FULL_VERSION"));
                Part? w = s.Parts.Work;
                Console.WriteLine("Work 部件: " + (w == null ? "(null)" : w.Name));
                if (w != null)
                {
                    var setup = w.CAMSetup;
                    Console.WriteLine("CAM 设置 : " + (setup == null ? "无" : "有"));
                }
                Console.WriteLine(">>> 连接成功");
            }
            catch (Exception ex)
            {
                Console.WriteLine(">>> 失败: " + ex.GetType().Name + " " + ex.Message);
                if (ex.InnerException != null)
                    Console.WriteLine("    内层: " + ex.InnerException.GetType().Name + " " + ex.InnerException.Message);
            }
            return;
        }

        if (args.Any(a => a.Equals("--console", StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine("TRT 外部客户端 (net48 + Remoting)");
            Console.WriteLine("目标框架: " + AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName);
            Console.WriteLine($"服务端口: {NxRemoting.DefaultPort}");
            Console.WriteLine($"服务在监听: {NxRemoting.Probe(NxRemoting.DefaultPort)}");
            return;
        }

        // 默认：主窗口
        Application.Run(new MainForm());
    }

    /// <summary>打开部件；若已打开则直接复用（避免"文件已存在"）</summary>
    private static Part OpenOrGet(NXOpen.Session s, string path)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        try
        {
            foreach (TaggedObject o in s.Parts.ToArray())
            {
                if (o is Part p && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
        }
        catch { }

        return (Part)s.Parts.OpenBaseDisplay(path, out _);
    }
}
