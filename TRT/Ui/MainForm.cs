using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NXOpen;
using NXOpen.CAM;

namespace TRT;

/// <summary>
/// 主窗口。界面布局在 MainForm.Designer.cs 中，可用设计器编辑。
///
/// 连接方式为 HTTP Remoting：
///   TRT.exe (net48) ──:4567──▶ NX 进程内的 TrtNxServer.dll
/// 连上之后所有 NX 调用都真的在 NX 进程里执行。
/// </summary>
public sealed partial class MainForm : Form
{
    private readonly Dictionary<string, Control> _pages = new();
    private readonly ToolpathPage _toolpathPage = new();
    private readonly CustomPathPage _customPathPage = new();

    private ToolLibraryPage? _toolLibPage;
    private PocketPage? _pocketPage;
    private TapStandardPage? _tapStdPage;
    private TapParamPage? _tapParamPage;
    private List<string> _partTools = new();

    private NXOpen.Session? _session;

    /// <summary>选中的实体 Tag（只存 Tag，不存对象代理，避免部件卸载后悬空引用）</summary>
    private Tag _selectedBodyTag;

    private bool _busy;

    private const int PageHeight = 480;

    /// <summary>参数面板快捷访问</summary>
    private ToolpathPanel Tp => _toolpathPage.Panel;

    public MainForm()
    {
        InitializeComponent();

        // 窗口/任务栏图标取 exe 内嵌图标（csproj 的 ApplicationIcon）
        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { }

        // ---- 事件接线 ----
        btnConnect.Click += OnConnect;
        btnClearLog.Click += (_, _) => txtLog.Clear();
        btnOpenLog.Click += (_, _) => LogService.OpenFolder();
        btnDatabase.Click += OnOpenDatabase;

        navTree.AfterSelect += OnNavAfterSelect;
        navTree.NodeMouseClick += OnNavClick;

        btnConnect.Tag = "primary";      // 主按钮（强调色）

        _toolpathPage.CreateRequested += OnCreateToolpath;
        _customPathPage.ImportRequested += OnImportClsf;

        // 选刀自动带参数时记一条日志
        Tp.ToolParamsApplied += (_, name) =>
            Log($"已从刀具库带出「{name}」的转速 / 进给 / 每刀深度");
        Tp.BodySelectRequested += OnSelectBody;
        Tp.FacesSelectRequested += OnSelectFaces;

        BuildNavNodes();

        // ---- 初始化服务 ----
        LogService.Ensure();

        if (ToolDb.EnsureCreated())
            Log($"刀具库: {ToolDb.Count()} 把刀具  数据库 {ToolDb.DatabaseName} @ {ToolDb.InstanceName}");
        else
            Log("[警告] 刀具库数据库不可用: " + ToolDb.LastError);

        ShowPage("connect");

        Log("TRT 已启动（外部客户端 · Remoting 模式）。");
        Log($"日志文件: {LogService.CurrentFile ?? "(不可写)"}");

        if (NxRemoting.Probe(NxRemoting.DefaultPort))
            Log($"检测到 NX 服务已在端口 {NxRemoting.DefaultPort} 监听。");
        else
            Log($"端口 {NxRemoting.DefaultPort} 暂无服务。请先在 NX 里执行：文件 → 执行 → NX Open → TrtNxServer.dll");

        // Windows 11 风格主题（递归应用到整棵控件树）
        Theme.Apply(this);
    }

    // ================= 左侧菜单节点 =================
    private void BuildNavNodes()
    {
        var root = new TreeNode("TRT 功能");
        root.Nodes.Add(MakeNode("连接 NX", "connect"));
        root.Nodes.Add(MakeNode("刀路创建", "toolpath"));
        root.Nodes.Add(MakeNode("自定义刀轨", "custompath"));

        var future = new TreeNode("预留功能");
        future.Nodes.Add(MakeNode("刀具库", "tools"));
        future.Nodes.Add(MakeNode("刀槽库", "pockets"));
        future.Nodes.Add(MakeNode("丝锥标准", "tapstd"));
        future.Nodes.Add(MakeNode("丝锥切削参数", "tapparam"));
        future.Nodes.Add(MakeNode("切削参数", "cutparam"));
        future.Nodes.Add(MakeNode("后处理输出", "post"));
        root.Nodes.Add(future);

        navTree.Nodes.Add(root);
        root.ExpandAll();
    }

    private static TreeNode MakeNode(string text, string key) => new(text) { Name = key, Tag = key };

    private void SelectNavNode(string key)
    {
        foreach (TreeNode top in navTree.Nodes)
        {
            TreeNode? hit = FindNode(top, key);
            if (hit != null) { navTree.SelectedNode = hit; return; }
        }
    }

    private static TreeNode? FindNode(TreeNode node, string key)
    {
        if (node.Tag as string == key) return node;
        foreach (TreeNode c in node.Nodes)
        {
            TreeNode? r = FindNode(c, key);
            if (r != null) return r;
        }
        return null;
    }

    private void OnNavAfterSelect(object? sender, TreeViewEventArgs e)
    {
        if (e.Node?.Tag is not string key) return;
        ShowPage(key);
    }

    private void OnNavClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Node?.Tag as string == "connect")
            OnConnect(sender, EventArgs.Empty);
    }

    // ================= 页面切换 =================
    private void ShowPage(string key)
    {
        Control page = GetPage(key);

        scrollHost.SuspendLayout();
        scrollHost.Controls.Clear();
        scrollHost.Controls.Add(page);
        scrollHost.ResumeLayout();
        scrollHost.AutoScrollPosition = System.Drawing.Point.Empty;

        SelectNavNode(key);

        if (key == "tools") _toolLibPage?.Reload();
        if (key == "toolpath" && _session != null) RefreshToolList();
    }

    private Control GetPage(string key)
    {
        if (_pages.TryGetValue(key, out Control? cached)) return cached;

        Control page;
        if (key == "toolpath") page = _toolpathPage;
        else if (key == "custompath") page = _customPathPage;
        else if (key == "connect") page = BuildHomePage();
        else if (key == "tools") page = BuildToolLibPage();
        else if (key == "pockets") page = BuildPocketPage();
        else if (key == "tapstd") page = BuildTapStdPage();
        else if (key == "tapparam") page = BuildTapParamPage();
        else page = BuildPlaceholderPage(key);

        // 页面一律填满内容区：
        // 不能给固定高度，否则点击内部控件会触发 AutoScroll 把页面滚走（工具栏会消失）
        page.Dock = DockStyle.Fill;
        Theme.Apply(page);          // 懒创建的页面也要套主题
        _pages[key] = page;
        return page;
    }

    private Control BuildHomePage() => new Label
    {
        Dock = DockStyle.Top,
        Height = PageHeight,
        TextAlign = ContentAlignment.MiddleCenter,
        Font = new Font("Microsoft YaHei UI", 11F),
        ForeColor = Color.DimGray,
        Text = "尚未连接 NX\r\n\r\n" +
               "第一步：在 NX 里执行一次服务端\r\n" +
               "    文件 → 执行 → NX Open → TrtNxServer.dll\r\n\r\n" +
               "第二步：点击左侧「连接 NX」"
    };

    private Control BuildToolLibPage()
    {
        _toolLibPage = new ToolLibraryPage { Dock = DockStyle.Fill };
        _toolLibPage.ImportRequested += OnImportToolsFromPart;
        _toolLibPage.ImportToNxRequested += OnImportLibToNx;
        return _toolLibPage;
    }

    private Control BuildPocketPage()
    {
        _pocketPage = new PocketPage { Dock = DockStyle.Fill };
        return _pocketPage;
    }

    private Control BuildTapStdPage()
    {
        _tapStdPage = new TapStandardPage { Dock = DockStyle.Fill };
        return _tapStdPage;
    }

    private Control BuildTapParamPage()
    {
        _tapParamPage = new TapParamPage { Dock = DockStyle.Fill };
        return _tapParamPage;
    }

    private Control BuildPlaceholderPage(string key)    {
        string title = key switch
        {
            "cutparam" => "切削参数",
            "post" => "后处理输出",
            _ => key
        };
        return new Label
        {
            Dock = DockStyle.Top,
            Height = PageHeight,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.DimGray,
            Font = new Font("Microsoft YaHei UI", 11F),
            Text = $"{title}\r\n\r\n（功能开发中，预留给后续需求）"
        };
    }

    // ================= 日志 =================
    private void Log(string msg)
    {
        LogService.Write(msg);

        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<string>(ShowLogLine), msg); } catch { }
            return;
        }
        ShowLogLine(msg);
    }

    private void ShowLogLine(string msg) => txtLog.AppendText($"{DateTime.Now:HH:mm:ss}  {msg}\r\n");

    private void SetBusy(bool busy, string? statusText = null)
    {
        _busy = busy;
        btnConnect.Enabled = !busy && _session == null;
        navTree.Enabled = !busy;
        _toolpathPage.SetCreateEnabled(!busy);
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;

        if (statusText != null)
        {
            lblStatus.Text = statusText;
            lblStatus.ForeColor = Color.DarkOrange;
        }
    }

    // ================= 刀具下拉 =================
    /// <summary>刀具下拉 = 刀具库（带工艺参数）+ 部件里已有的刀具</summary>
    private void RefreshToolList()
    {
        List<ToolDef> lib = ToolDb.Load();

        Tp.SetTools(lib, _partTools);

        int withParams = 0;
        foreach (ToolDef t in lib) if (t.HasProcessData) withParams++;

        Log($"刀具下拉：刀具库 {lib.Count} 把（含工艺参数 {withParams} 把）+ 部件 {_partTools.Count} 把");
    }

    // ================= 数据库浏览器 =================
    private void OnOpenDatabase(object? sender, EventArgs e)
    {
        if (!ToolDb.EnsureCreated())
        {
            Log("[失败] 数据库不可用: " + ToolDb.LastError);
            MessageBox.Show("无法连接数据库：\n\n" + ToolDb.LastError, "数据库",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        Log($"打开数据库浏览器: {ToolDb.DatabaseName} @ {ToolDb.InstanceName}");
        using var f = new DbViewerForm($"TRT 数据库 — {ToolDb.DatabaseName}", ToolDb.Describe());
        f.ShowDialog(this);
        Log("数据库浏览器已关闭");
    }

    // ================= 连接 =================
    private sealed class ConnectInfo
    {
        public string? Error;
        public string? PartName;
        public string? Version;
        public bool HasCam;
        public List<string> Tools = new();
        public bool PortOpen;
    }

    private ConnectInfo ConnectCore(int port, Action<string> log)
    {
        var r = new ConnectInfo();

        r.PortOpen = NxRemoting.Probe(port);
        if (!r.PortOpen)
        {
            r.Error = $"端口 {port} 没有服务在监听。\n\n请先在 NX 里执行：\n  文件 → 执行 → NX Open → TrtNxServer.dll";
            return r;
        }

        NxRemoting.Connect(port, log);

        NXOpen.Session s = NxRemoting.Session!;
        try { r.Version = s.GetEnvironmentVariableValue("UGII_FULL_VERSION"); } catch { }

        Part? work = s.Parts.Work;
        if (work == null) return r;

        r.PartName = work.Name;
        try
        {
            CAMSetup? setup = work.CAMSetup;
            r.HasCam = setup != null;
            if (setup != null)
            {
                // Remoting 下不能 foreach（枚举器无法序列化），必须 ToArray()
                TaggedObject[] groups = setup.CAMGroupCollection.ToArray();
                foreach (TaggedObject o in groups)
                {
                    if (o is NXOpen.CAM.Tool t) r.Tools.Add(t.Name);
                }
                log($"组总数 {groups.Length}，其中刀具 {r.Tools.Count} 把");
            }
        }
        catch (Exception ex) { log("读取刀具: " + Describe(ex)); }

        return r;
    }

    private async void OnConnect(object? sender, EventArgs e)
    {
        if (_busy) return;
        if (_session != null) { Log("已经连接，无需重复连接。"); return; }

        SetBusy(true, "NX 状态：正在连接 ...");
        Log("正在连接 NX 服务 ...");

        try
        {
            ConnectInfo info = await Task.Run(() => ConnectCore(NxRemoting.DefaultPort, Log));

            if (info.Error != null)
            {
                Log("[失败] " + info.Error.Replace("\n", " "));
                return;
            }

            _session = NxRemoting.Session;

            // 换了部件，之前选的实体 Tag 作废
            _selectedBodyTag = default;
            Tp.SetBodyText("");
            Tp.SetFacesText("");

            if (info.PartName == null)
            {
                Log("[已连接] 但 NX 里没有打开的部件 —— 请先打开一个加工部件");
                lblStatus.Text = "NX 状态：已连接（无部件）";
                lblStatus.ForeColor = Color.DarkOrange;
                return;
            }

            Log($"[已连接] 当前部件: {info.PartName}" +
                (string.IsNullOrEmpty(info.Version) ? "" : $"   NX {info.Version}"));
            lblStatus.Text = $"NX 状态：已连接 — {info.PartName}";
            lblStatus.ForeColor = Color.SeaGreen;

            if (info.Tools.Count > 0)
            {
                _partTools = info.Tools;
                Log($"部件里原有 {info.Tools.Count} 把刀具");
            }
            RefreshToolList();
            if (!info.HasCam) Log("该部件没有 CAM 设置，无法创建刀路。");
        }
        catch (Exception ex)
        {
            Log("[失败] 连接异常: " + Describe(ex));
            _session = null;
        }
        finally
        {
            SetBusy(false);
            if (_session == null)
            {
                lblStatus.Text = "NX 状态：未连接";
                lblStatus.ForeColor = Color.DimGray;
            }
        }
    }

    private static string Describe(Exception ex)
    {
        var sb = new System.Text.StringBuilder();
        Exception? e = ex;
        int d = 0;
        while (e != null && d++ < 4)
        {
            sb.Append(e.GetType().Name).Append(": ");
            try { sb.Append(e.Message); } catch { sb.Append("(不可读)"); }
            if (e.InnerException != null) sb.Append(" | ");
            e = e.InnerException;
        }
        return sb.ToString();
    }

    // ================= 从部件导入刀具 =================
    private async void OnImportToolsFromPart(object? sender, EventArgs e)
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        SetBusy(true, "NX 状态：正在读取部件刀具 ...");
        Log("开始从 NX 部件导入刀具 ...");

        NXOpen.Session session = _session;
        try
        {
            ToolImporter.Result? res = await Task.Run(() =>
            {
                Part? work = session.Parts.Work;
                if (work == null) { Log("[失败] NX 里没有打开的部件"); return null; }

                CAMSetup? setup = work.CAMSetup;
                if (setup == null) { Log("[失败] 当前部件不是加工部件"); return null; }

                Log($"部件: {work.Name}");
                return ToolImporter.Import(setup, Log);
            });

            if (res == null) return;
            if (res.Error != null) { Log("[失败] " + res.Error); return; }
            if (res.Tools.Count == 0) { Log("没有可导入的刀具。"); return; }

            if (_toolLibPage == null) return;
            var (updated, added) = _toolLibPage.ApplyImported(res.Tools);
            Log($"已合并：更新 {updated} 把，新增 {added} 把 —— 记得点「保存到数据库」");
        }
        catch (Exception ex)
        {
            Log("[异常] " + Describe(ex));
        }
        finally
        {
            SetBusy(false);
            lblStatus.Text = "NX 状态：已连接";
            lblStatus.ForeColor = Color.SeaGreen;
        }
    }

    // ================= 刀具库 → NX =================
    /// <summary>
    /// 把刀具库里的刀具批量导入 NX：按每把刀的 PocketNo 建/复用刀槽，
    /// 再建刀并挂到刀槽下。选中的行优先，没选中就导入全部。
    /// </summary>
    private async void OnImportLibToNx(object? sender, EventArgs e)
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        List<ToolDef> tools = _toolLibPage?.GetToolsForImport() ?? new List<ToolDef>();
        if (tools.Count == 0) { Log("刀具库是空的，没有可导入的刀具。"); return; }

        SetBusy(true, $"NX 状态：正在导入 {tools.Count} 把刀具 ...");
        Log($"开始把刀具库导入 NX，共 {tools.Count} 把 ...");

        NXOpen.Session session = _session;
        try
        {
            (int ok, int fail, string err) = await Task.Run(() =>
            {
                Part? w = session.Parts.Work;
                if (w == null) return (0, 0, "[失败] NX 里没有打开的部件");

                CAMSetup? setup = w.CAMSetup;
                if (setup == null) return (0, 0, "[失败] 当前部件不是加工部件");

                int ok = 0, fail = 0;

                foreach (ToolDef t in tools)
                {
                    Log($"—— {t.Name} ——");
                    NCGroup? g = ToolResolver.Resolve(setup, t.Name, t, Log);
                    if (g != null) ok++; else fail++;
                }

                return (ok, fail, "");
            });

            if (err.Length > 0)
            {
                Log(err);
            }
            else
            {
                Log($"[完成] 导入成功 {ok} 把，失败 {fail} 把");
                if (_toolLibPage != null) _toolLibPage.SetStatus($"✔ 已导入 NX：成功 {ok} 把", fail == 0);
            }
        }
        catch (Exception ex)
        {
            Log("[异常] " + Describe(ex));
        }
        finally
        {
            SetBusy(false);
            lblStatus.Text = "NX 状态：已连接";
            lblStatus.ForeColor = Color.SeaGreen;
        }
    }

    // ================= 选择实体 / 面 =================
    private void OnSelectBody(object? sender, EventArgs e) => _ = SelectAsync(true);

    private void OnSelectFaces(object? sender, EventArgs e) => _ = SelectAsync(false);

    private async Task SelectAsync(bool body)
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        SetBusy(true, body ? "NX 状态：请在 NX 窗口中选择实体 ..." : "NX 状态：请在 NX 窗口中选择面 ...");
        Log(body ? "请在 NX 图形窗口中选择一个实体 ..." : "请在 NX 图形窗口中选择加工面 ...");

        try
        {
            NXObject[]? picked = await Task.Run(() =>
            {
                UI ui = NxRemoting.Ui!;
                var scope = NXOpen.Selection.SelectionScope.WorkPart;

                if (body)
                {
                    NXObject? obj = null;
                    Point3d cursor;
                    ui.SelectionManager.SelectObject("选择几何体", "选择几何体", scope,
                        false, false, out obj, out cursor);
                    return obj == null ? null : new[] { obj };
                }
                else
                {
                    NXObject[]? objs = null;
                    ui.SelectionManager.SelectObjects("选择加工面", "选择加工面", scope,
                        false, false, out objs);
                    return objs;
                }
            });

            if (picked == null || picked.Length == 0) { Log("没有选中任何对象。"); return; }

            if (body)
            {
                _selectedBodyTag = picked[0].Tag;
                string txt = $"{picked[0].GetType().Name} #{picked[0].Tag}";
                Tp.SetBodyText(txt);
                Log($"已选择几何体: {txt}");
            }
            else
            {
                string txt = string.Join(", ", picked.Select(o => $"面#{o.Tag}"));
                Tp.SetFacesText(txt);
                Log($"已选择 {picked.Length} 个加工面");
            }
        }
        catch (Exception ex)
        {
            Log("[失败] 选择: " + Describe(ex));
        }
        finally
        {
            SetBusy(false);
            lblStatus.Text = "NX 状态：已连接";
            lblStatus.ForeColor = Color.SeaGreen;
        }
    }

    // ================= 导入自定义刀轨 CLSF =================
    private async void OnImportClsf(object? sender, string file)
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        SetBusy(true, "NX 状态：正在导入 CLSF ...");
        Log("导入 CLSF: " + System.IO.Path.GetFileName(file));

        NXOpen.Session session = _session;
        try
        {
            string result = await Task.Run(() =>
            {
                Part? w = session.Parts.Work;
                if (w == null) return "[失败] NX 里没有打开的部件";

                CAMSetup? setup = w.CAMSetup;
                int before = setup == null ? 0 : setup.CAMGroupCollection.ToArray().Length;

                NxRemoting.Uf!.Clsf.Import(w.Tag, file);

                setup = w.CAMSetup;
                int after = setup == null ? 0 : setup.CAMGroupCollection.ToArray().Length;

                return $"组数 {before} → {after}";
            });

            if (result.StartsWith("[失败]"))
            {
                Log(result);
                _customPathPage.SetStatus("导入失败", false);
            }
            else
            {
                Log("[成功] CLSF 已导入 NX    " + result);
                _customPathPage.SetStatus("✔ 已导入 NX", true);
            }
        }
        catch (Exception ex)
        {
            Log("[失败] 导入 CLSF: " + Describe(ex));
            _customPathPage.SetStatus("导入失败", false);
        }
        finally
        {
            SetBusy(false);
            lblStatus.Text = "NX 状态：已连接";
            lblStatus.ForeColor = Color.SeaGreen;
        }
    }

    // ================= 创建刀路 =================
    private async void OnCreateToolpath(object? sender, EventArgs e)
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        ToolpathSettings? st = Tp.GetSettings();
        if (st == null) return;

        (string typeName, string subtypeName) = MapOperationType(st.OperationType);
        string toolName = Tp.SelectedToolName;

        Log($"参数: 名称={st.OperationName} 类型={st.OperationType} 刀具={toolName} 步距={st.Stepover}");
        Log($"映射: {st.OperationType} -> type={typeName}, subtype={subtypeName}");

        SetBusy(true, "NX 状态：正在生成刀路 ...");

        NXOpen.Session session = _session;
        try
        {
            await Task.Run(() =>
            {
                Part? work = session.Parts.Work;
                if (work == null) { Log("[失败] NX 里没有打开的部件"); return; }
                OpCreate.OnPart(session, work, typeName, subtypeName, st.OperationName, toolName, st, _selectedBodyTag, Log);
            });
        }
        catch (Exception ex)
        {
            Log("[异常] " + Describe(ex));
        }
        finally
        {
            SetBusy(false);
            lblStatus.Text = "NX 状态：已连接";
            lblStatus.ForeColor = Color.SeaGreen;
        }
    }

    private static (string, string) MapOperationType(string cn) => cn switch
    {
        "平面铣" => ("mill_planar", "PLANAR_MILL"),
        "型腔铣" => ("mill_contour", "CAVITY_MILL"),
        "等高轮廓铣" => ("mill_contour", "ZLEVEL_PROFILE_STEEP"),
        "曲面轮廓" => ("mill_contour", "AREA_MILL"),
        "孔铣" => ("mill_planar", "PLANAR_PROFILING"),
        _ => ("mill_planar", "PLANAR_MILL")
    };
}
