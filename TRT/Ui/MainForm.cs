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

    /// <summary>已打开的独立窗口（key → 窗口），用于防止重复打开</summary>
    private readonly Dictionary<string, PageWindow> _windows = new();
    private List<string> _partTools = new();

    private NXOpen.Session? _session;
    private Button? _btnDisconnect;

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

        navTree.AfterSelect += OnNavAfterSelect;

        btnConnect.Tag = "primary";      // 主按钮（强调色）

        // 「断开 NX」按钮：放在「日志目录」右边
        _btnDisconnect = new Button
        {
            Text = "断开 NX",
            Location = new System.Drawing.Point(382, 46),
            Size = new Size(112, 34),
            UseVisualStyleBackColor = true
        };
        _btnDisconnect.Click += OnDisconnect;
        topPanel.Controls.Add(_btnDisconnect);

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
        // 直接挂在树上，不要「TRT 功能」这一层父节点
        // 「连接 NX」不在树上——顶部已经有按钮（btnConnect）
        navTree.Nodes.Add(MakeNode("工序创建", "opwin"));
        navTree.Nodes.Add(MakeNode("自定义刀轨", "custompath"));

        // 工具库 / 文档库 是入口页：点击后显示卡片，卡片再打开独立窗口
        // 所以树上不再挂子节点（子节点进树会让「同一功能有两个入口」）
        navTree.Nodes.Add(MakeNode("工具库", "hub_tools"));
        navTree.Nodes.Add(MakeNode("文档库", "hub_docs"));
    }

    /// <summary>
    /// 页面 key → 树上应该高亮的节点 key。
    /// 子页面（刀具库/刀槽库/…）没有自己的节点，就高亮所属入口。
    /// </summary>
    private static string NavKeyFor(string pageKey) => pageKey switch
    {
        "tools" or "pockets" or "db" => "hub_tools",
        "tapstd" or "tapparam" => "hub_docs",
        _ => pageKey
    };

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

    // ================= 页面切换 =================
    private void ShowPage(string key)
    {
        Control page = GetPage(key);

        scrollHost.SuspendLayout();
        scrollHost.Controls.Clear();
        scrollHost.Controls.Add(page);
        scrollHost.ResumeLayout();
        scrollHost.AutoScrollPosition = System.Drawing.Point.Empty;

        SelectNavNode(NavKeyFor(key));

        if (key == "opwin") OpenOperationWindow();

        if (key == "tools") _toolLibPage?.Reload();
    }

    private Control GetPage(string key)
    {
        if (_pages.TryGetValue(key, out Control? cached)) return cached;

        Control page;
        if (key == "custompath") page = _customPathPage;
        else if (key == "connect") page = BuildHomePage();
        else if (key == "hub_tools") page = BuildHubTools();
        else if (key == "hub_docs") page = BuildHubDocs();
        else if (key == "opwin") page = BuildOpWindowPage();
        else if (key == "tools") page = BuildToolLibPage();
        else if (key == "pockets") page = BuildPocketPage();
        else if (key == "tapstd") page = BuildTapStdPage();
        else if (key == "tapparam") page = BuildTapParamPage();
        else if (key == "db") page = BuildDbPage();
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
               "第二步：点击顶部「连接 NX」按钮"
    };

    // ================= 入口页（工具库 / 文档库）=================
    private Control BuildHubTools()
    {
        var hub = new HubPage("工具库", "刀具与刀槽是两套独立数据，数据库浏览器可查看原始表");
        hub.AddCard("tools", "刀具库", "名称 / 类型 / 几何尺寸 / 工艺参数 / 刀槽分配");
        hub.AddCard("pockets", "刀槽库", "刀槽编号 / 名称 / 容量（NX 机床视图的刀位）");
        hub.AddCard("db", "数据库", $"查看 TrtToolLib 里的原始表：{ToolDb.DatabaseName}");
        hub.CardOpened += (_, k) => OpenWindow(k);
        return hub;
    }

    private Control BuildHubDocs()
    {
        var hub = new HubPage("文档库", "标准数据与工艺参数，供刀具库和建刀流程查询");
        hub.AddCard("tapstd", "丝锥标准", "112 条：公制粗牙/细牙、英制 UNC/UNF/BSW、管螺纹，含螺距与底孔");
        hub.AddCard("tapparam", "丝锥切削参数", "16 组：4 材料 × 2 丝锥类型 × 2 规格段 → 推荐转速/进给");
        hub.CardOpened += (_, k) => OpenWindow(k);
        return hub;
    }

    // ================= 工序创建窗口 =================
    private OperationWindow? _opWindow;
    private Tag _winBodyTag;
    private bool _openingOpWindow;


    private Control BuildOpWindowPage()
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.WindowBg };

        var title = new Label
        {
            Text = "工序创建",
            Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new System.Drawing.Point(24, 20)
        };

        var sub = new Label
        {
            Text = "独立窗口，按 NX 工序对话框的分类组织参数（主要 / 几何体 / 进给率和速度 …）",
            Font = new Font("Microsoft YaHei UI", 9F),
            ForeColor = Theme.TextMuted,
            AutoSize = true,
            Location = new System.Drawing.Point(26, 56)
        };

        var btn = new Button
        {
            Text = "打开工序创建窗口",
            Size = new Size(220, 44),
            Location = new System.Drawing.Point(28, 96),
            Tag = "primary",
            Font = new Font("Microsoft YaHei UI", 10F),
            UseVisualStyleBackColor = true
        };
        btn.Click += (_, _) => OpenOperationWindow();

        var btnEdit = new Button
        {
            Text = "编辑已有工序的非切削参数",
            Size = new Size(240, 44),
            Location = new System.Drawing.Point(264, 96),
            Font = new Font("Microsoft YaHei UI", 10F),
            UseVisualStyleBackColor = true
        };
        btnEdit.Click += (_, _) => _ = OpenEditExistingNonCutting();

        var tip = new Label
        {
            Text = "窗口里可以设置：工序类型、刀具、部件、切削区域（可多个集）、转速进给\r\n" +
                   "点窗口右下角「创建刀路」就会在 NX 里建好工序并生成刀路。",
            Font = new Font("Microsoft YaHei UI", 9F),
            ForeColor = Theme.TextMuted,
            AutoSize = true,
            Location = new System.Drawing.Point(28, 156)
        };

        host.Controls.Add(title);
        host.Controls.Add(sub);
        host.Controls.Add(btn);
        host.Controls.Add(btnEdit);
        host.Controls.Add(tip);
        return host;
    }

    /// <summary>
    /// 修改“已有”原生工序（平面铣/型腔铣/等高轮廓铣）的非切削参数：
    /// 选工序 → 读回当前非切削值 → 打开编辑窗口 → 写回 NX 并重新生成刀路。
    /// </summary>
    private async Task OpenEditExistingNonCutting()
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        Part? work = _session.Parts.Work;
        if (work?.CAMSetup == null)
        {
            Log("[失败] NX 里没有打开的加工部件");
            return;
        }

        var ops = work.CAMSetup.CAMOperationCollection.ToArray()
            .OfType<NXOpen.CAM.Operation>()
            .Where(o => o is NXOpen.CAM.PlanarMilling
                     or NXOpen.CAM.CavityMilling
                     or NXOpen.CAM.ZLevelMilling)
            .ToList();
        if (ops.Count == 0)
        {
            MessageBox.Show("当前部件里没有平面铣 / 型腔铣 / 等高轮廓铣工序。\r\n" +
                "（全功能加工的非切削参数存在工序属性里，本入口暂不支持）",
                "没有可编辑的工序", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        NXOpen.CAM.Operation? chosen = PickOperation(ops);
        if (chosen == null) { Log("[取消] 未选择工序"); return; }

        SetBusy(true, "NX 状态：正在读取工序非切削参数 ...");
        try
        {
            var values = await Task.Run(() => OpCreate.ReadNonCutting(work.CAMSetup!, chosen, Log));
            if (values == null)
            {
                MessageBox.Show("读取该工序的非切削参数失败，详见 TRT 日志。",
                    "读取失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var w = new OperationWindow(nonCuttingEditOnly: true);
            w.LoadNonCutting(values);
            w.ApplyRequested += async (_, _) => await ApplyNonCuttingToExisting(chosen, w.GetNonCuttingSettings());
            w.Show(this);
            Log($"[编辑已有工序] 已打开 {chosen.Name} 的非切削参数（封闭={values.ClosedType} 开放={values.OpenType} 退刀={values.RetractType}）");
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>简单列表对话框：让用户从部件里的工序中选一个</summary>
    private static NXOpen.CAM.Operation? PickOperation(List<NXOpen.CAM.Operation> ops)
    {
        using var dlg = new Form
        {
            Text = "选择要编辑的工序",
            Size = new Size(520, 420),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Theme.WindowBg,
            Font = new Font("Microsoft YaHei UI", 9F)
        };
        var list = new ListBox { Dock = DockStyle.Fill, Font = new Font("Microsoft YaHei UI", 9.5F) };
        foreach (var o in ops)
            list.Items.Add($"{o.Name}    [{o.GetType().Name}]");
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 12, 8) };
        var ok = new Button { Text = "确定", Size = new Size(90, 32), UseVisualStyleBackColor = true };
        var cancel = new Button { Text = "取消", Size = new Size(90, 32), UseVisualStyleBackColor = true };
        bottom.Controls.Add(ok);
        bottom.Controls.Add(cancel);
        dlg.Controls.Add(list);
        dlg.Controls.Add(bottom);
        ok.Click += (_, _) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
        cancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        dlg.Shown += (_, _) => { if (list.Items.Count > 0) list.SelectedIndex = 0; };
        dlg.ShowDialog();
        if (dlg.DialogResult != DialogResult.OK || list.SelectedIndex < 0) return null;
        return ops[list.SelectedIndex];
    }

    /// <summary>把编辑窗口里的非切削参数写回已有原生工序并重新生成刀路</summary>
    private async Task ApplyNonCuttingToExisting(NXOpen.CAM.Operation op, ToolpathSettings st)
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        Part? work = _session.Parts.Work;
        if (work?.CAMSetup == null) { Log("[失败] NX 里没有打开的加工部件"); return; }

        SetBusy(true, "NX 状态：正在写回非切削参数 ...");
        try
        {
            bool ok = await Task.Run(() =>
                OpCreate.ApplyNonCuttingToExisting(work.CAMSetup!, op, st, Log));
            if (!ok)
            {
                MessageBox.Show("写回非切削参数失败：\r\n" + OpCreate.LastFailure +
                    "\r\n\r\n详见 TRT 日志。", "修改失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Log($"[完成] 工序 {op.Name} 的非切削参数已更新并重新生成刀路");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OpenOperationWindow()
    {
        Log("[入口] 点开创建工序窗口");

        if (_session == null) { Log("请先连接 NX。"); return; }

        if (_opWindow != null && !_opWindow.IsDisposed)
        {
            _opWindow.Activate();
            return;
        }
        if (_openingOpWindow) return;
        _openingOpWindow = true;

        // 先读 NX WORKPIECE（只读）：MCS、已有部件、毛坯、检查体
        WorkpieceInfo? info = null;
        try
        {
            Session s = _session;
            SetBusy(true, "NX 状态：读取 WORKPIECE ...");
            info = await Task.Run(() =>
            {
                Part? work = s.Parts.Work;
                if (work?.CAMSetup == null) return null;
                return WorkpieceReader.Read(s, work.CAMSetup, Log);
            });
        }
        catch (Exception ex) { Log("[警告] 读取 WORKPIECE 失败: " + Describe(ex)); }
        finally
        {
            SetBusy(false);
            _openingOpWindow = false;
            if (_session != null)
            {
                try
                {
                    Part? work = _session.Parts.Work;
                    lblStatus.Text = work == null ? "NX 状态：已连接（无部件）" : $"NX 状态：已连接 — {work.Name}";
                    lblStatus.ForeColor = work == null ? Color.DarkOrange : Color.SeaGreen;
                }
                catch { lblStatus.Text = "NX 状态：已连接"; lblStatus.ForeColor = Color.SeaGreen; }
            }
        }

        if (_session == null) return;

        _winBodyTag = _selectedBodyTag;

        var w = new OperationWindow();
        _opWindow = w;

        var names = new List<string>();
        List<ToolDef> defs = ToolDb.Load();
        foreach (ToolDef t in defs) names.Add(t.Name);
        foreach (string t in _partTools) if (!names.Contains(t)) names.Add(t);

        w.SetTools(names, defs);

        // ---- 回填 WORKPIECE 已有内容（只读；毛坯/检查体已有就沿用）----
        if (info != null && info.Found)
        {
            w.SetMcsText(info.McsText);

            if (Convert.ToInt32(_selectedBodyTag) == 0 && Convert.ToInt32(info.FirstBodyTag) != 0)
            {
                _winBodyTag = info.FirstBodyTag;
                w.SetBodyFromWorkpiece(info.BodyText);
            }
            else if (Convert.ToInt32(_selectedBodyTag) != 0)
            {
                w.SetBodyText($"已选实体 #{_selectedBodyTag}");
            }

            w.SetBlank(default(NXOpen.Tag), info.BlankText);
            w.SetCheck(default(NXOpen.Tag), info.CheckText);

            Log($"[几何] WORKPIECE：MCS={info.McsName}，部件={(info.HasPart ? info.Bodies.Count + " 个实体" : "未设置")}，毛坯={(info.HasBlank ? info.BlankKind : "未设置")}，检查体={(info.HasCheck ? info.CheckObjectCount + " 个对象" : "无")}");
        }
        else
        {
            w.SetMcsText("未找到 WORKPIECE / MCS");
        }

        int withProc = defs.Count(d => d.SurfaceSpeed > 0 || d.FeedPerTooth > 0);
        Log($"工序窗口刀具：库 {defs.Count} 把（{withProc} 把带工艺参数）+ 部件 {_partTools.Count} 把");

        w.BodySelectRequested += async (_, _) => await PickForOpWindow("body");
        w.BlankSelectRequested += async (_, _) => await PickForOpWindow("blank");
        w.CheckSelectRequested += async (_, _) => await PickForOpWindow("check");
        w.FacesSelectRequested += async (_, _) => await PickForOpWindow("area");
        w.BoundarySelectRequested += async (_, _) => await PickForOpWindow("boundary");
        w.FloorSelectRequested += async (_, _) => await PickForOpWindow("floor");
        w.TopSelectRequested += async (_, _) => await PickForOpWindow("top");
        w.TrajectorySelectRequested += async (_, _) => await PickForOpWindow("trajectory");
        w.PointsPickRequested += async (_, _) => await PickCutLayerPoints();
        w.ApplyRequested += async (_, _) => await CreateFromOpWindow(w.LastSettings, w.LastCutSets,
            w.LastBlankTag, w.LastCheckTag, w.LastBoundaryTags, w.LastFloorTag, w.LastTrajectoryTags,
            w.LastTopTag);

        w.FormClosed += async (_, _) =>
        {
            ToolpathSettings? st = w.LastSettings;
            List<Tag[]> sets = w.LastCutSets;
            Tag bTag = w.LastBlankTag;
            Tag cTag = w.LastCheckTag;
            Tag[] bndTags = w.LastBoundaryTags;
            Tag flrTag = w.LastFloorTag;
            Tag[] trajTags = w.LastTrajectoryTags;
            Tag topTag = w.LastTopTag;
            if (w.DialogResult == DialogResult.OK && st != null)
                await CreateFromOpWindow(st, sets, bTag, cTag, bndTags, flrTag, trajTags, topTag);

            _opWindow = null;
        };

        w.Show(this);
        Log("打开工序创建窗口");
    }

    /// <summary>面的选择掩码：类型=实体(70)，子类型=面(2)，实体子类型=任意面(20)</summary>
    private static NXOpen.Selection.MaskTriple[] FaceMask() => new[]
    {
        new NXOpen.Selection.MaskTriple(
            NXOpen.UF.UFConstants.UF_solid_type,
            NXOpen.UF.UFConstants.UF_solid_face_subtype,
            NXOpen.UF.UFConstants.UF_UI_SEL_FEATURE_ANY_FACE)
    };

    /// <summary>体的选择掩码：类型=实体(70)，子类型=体(0)</summary>
    private static NXOpen.Selection.MaskTriple[] BodyMask() => new[]
    {
        new NXOpen.Selection.MaskTriple(
            NXOpen.UF.UFConstants.UF_solid_type,
            NXOpen.UF.UFConstants.UF_solid_body_subtype,
            NXOpen.UF.UFConstants.UF_UI_SEL_FEATURE_BODY)
    };

    /// <summary>边的选择掩码：类型=实体(70)，子类型=边(3)，实体子类型=任意边</summary>
    private static NXOpen.Selection.MaskTriple[] EdgeMask() => new[]
    {
        new NXOpen.Selection.MaskTriple(
            NXOpen.UF.UFConstants.UF_solid_type,
            NXOpen.UF.UFConstants.UF_solid_edge_subtype,
            NXOpen.UF.UFConstants.UF_UI_SEL_FEATURE_ANY_EDGE)
    };

    /// <summary>在 NX 里选对象，结果回填到工序窗口</summary>
    private async Task PickForOpWindow(string kind)
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        bool isFace = kind == "area" || kind == "floor" || kind == "top";
        bool isBoundary = kind == "boundary";
        bool isTrajectory = kind == "trajectory";

        string label = kind switch
        {
            "body" => "部件",
            "blank" => "毛坯",
            "check" => "检查体",
            "boundary" => "边界（曲线/边）",
            "floor" => "底面（面）",
            "top" => "顶面（面）",
            "trajectory" => "轨迹边（边/曲线）",
            _ => "切削区域"
        };

        SetBusy(true, $"NX 状态：请选择{label} ...");
        Log($"请在 NX 图形窗口中选择{label}{((isBoundary || isTrajectory) ? "（边/曲线）" : isFace ? "的面" : "（实体）")} ...");
        FocusNxForPick();

        try
        {
            NXObject[]? picked = await Task.Run(() =>
            {
                UI ui = NxRemoting.Ui!;
                var scope = NXOpen.Selection.SelectionScope.WorkPart;

                if (isBoundary || isTrajectory)
                {
                    NXObject[]? bObjs = null;
                    ui.SelectionManager.SelectObjects($"选择{label}", $"选择{label}", scope,
                        NXOpen.Selection.SelectionAction.ClearAndEnableSpecific,
                        false, false, EdgeMask(), out bObjs);
                    return bObjs;
                }

                if (!isFace)
                {
                    NXObject? obj = null;
                    Point3d cursor;
                    ui.SelectionManager.SelectObject($"选择{label}（实体）", $"选择{label}", scope,
                        NXOpen.Selection.SelectionAction.ClearAndEnableSpecific,
                        false, false, BodyMask(), out obj, out cursor);
                    return obj == null ? null : new[] { obj };
                }

                NXObject[]? objs = null;
                ui.SelectionManager.SelectObjects($"选择{label}（面）", $"选择{label}", scope,
                    NXOpen.Selection.SelectionAction.ClearAndEnableSpecific,
                    false, false, FaceMask(), out objs);
                return objs;
            });

            if (picked == null || picked.Length == 0) { Log("没有选中任何对象。"); return; }

            if (kind == "area")
            {
                _opWindow?.AddCutSet(picked.Select(o => o.Tag).ToArray());
                Log($"已添加切削区域集: {picked.Length} 个面");
                return;
            }

            if (kind == "boundary")
            {
                Tag[] bndTags = picked.Select(o => o.Tag).ToArray();
                _opWindow?.SetBoundary(bndTags, $"已选 {bndTags.Length} 条曲线/边");
                Log($"已选择边界: {bndTags.Length} 条曲线/边");
                return;
            }

            if (kind == "trajectory")
            {
                Tag[] trajTags = picked.Select(o => o.Tag).ToArray();
                _opWindow?.SetTrajectory(trajTags, $"已选 {trajTags.Length} 条边（创建时写入属性快照）");
                Log($"已选择轨迹边: {trajTags.Length} 条边（创建时离散写入工序属性快照）");
                return;
            }

            if (kind == "floor")
            {
                Tag ftag = picked[0].Tag;
                string ftxt = $"{picked[0].GetType().Name} #{ftag}";
                _opWindow?.SetFloor(ftag, ftxt);
                Log($"已选择底面: {ftxt}");
                return;
            }

            if (kind == "top")
            {
                Tag ttag = picked[0].Tag;
                string ttxt = $"{picked[0].GetType().Name} #{ttag}";
                _opWindow?.SetTop(ttag, ttxt);
                Log($"已选择顶面（顶部平面 = 刀路 Z 顶点）: {ttxt}");
                return;
            }

            Tag tag = picked[0].Tag;
            string txt = $"{picked[0].GetType().Name} #{tag}";

            switch (kind)
            {
                case "body":
                    _winBodyTag = tag;
                    _opWindow?.SetBodyText(txt);
                    break;
                case "blank":
                    _opWindow?.SetBlank(tag, txt);
                    break;
                case "check":
                    _opWindow?.SetCheck(tag, txt);
                    break;
            }

            Log($"已选择{label}: {txt}");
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
            FocusTrTAfterPick();
        }
    }

    /// <summary>
    /// 全功能加工切削层：用 NX「点」对话框（捕捉点）从模型取点，按 WORKPIECE 的 MCS 换算 Z。
    /// 每次点「选模型点」只取一个点，点「确定」后立即返回 TRT：
    ///   · 绝对模式：该点 Z 并入 Z 列表；要多层就再点一次「选模型点」；
    ///   · 增量模式：该点 Z 作为起始 Z。
    ///
    /// 说明：NX 的 Open C 交互对话框（DA2）必须先 UF_UI_lock_ug_access，
    /// 否则会报「对话框区域 2 当前不可用」；选点前 NX 界面不能处于其他对话框状态。
    /// </summary>
    private async Task PickCutLayerPoints()
    {
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        bool absMode = _opWindow?.IsAbsoluteZMode ?? true;
        SetBusy(true, "NX 状态：请在 NX「点」对话框里选模型点 ...");
        Log("请在 NX「点」对话框里选一个模型点（下拉可选：自动判断点 / 端点 / 控制点 / 交点 / 圆心 / 象限点 / 曲线或边上的点 / 面上的点等）；点「确定」后回到 TRT，要再加一层就再点一次「选模型点」。");
        FocusNxForPick();

        try
        {
            PickPointsResult res = await Task.Run(() => PickPointsViaNx());

            if (!string.IsNullOrEmpty(res.Error))
            {
                Log("[失败] 选模型点: " + res.Error);
                return;
            }
            if (res.Absolute.Count == 0)
            {
                Log("没有选点（已取消）。");
                return;
            }

            for (int i = 0; i < res.Absolute.Count; i++)
            {
                double[] a = res.Absolute[i];
                double[] m = res.Mcs[i];
                Log($"  模型点 {i + 1}: 绝对({F3(a[0])}, {F3(a[1])}, {F3(a[2])}) → MCS({F3(m[0])}, {F3(m[1])}, {F3(m[2])})，取 Z={F3(m[2])}");
            }

            double[] zs = res.Mcs.Select(m => m[2]).ToArray();
            _opWindow?.ApplyPickedZ(zs);
            Log($"已取模型点的 Z，填入切削层（{(absMode ? "绝对 Z 列表" : "增量起始 Z")}）。");
        }
        catch (Exception ex)
        {
            Log("[失败] 选模型点: " + Describe(ex));
        }
        finally
        {
            SetBusy(false);
            lblStatus.Text = "NX 状态：已连接";
            lblStatus.ForeColor = Color.SeaGreen;
            FocusTrTAfterPick();
        }
    }

    private sealed class PickPointsResult
    {
        public readonly List<double[]> Absolute = new();
        public readonly List<double[]> Mcs = new();
        public string Error = "";
    }

    private static string F3(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>在后台线程里调 NX：加锁 → 取一个「点」对话框 → 解锁 → 读 MCS 并换算。</summary>
    private static PickPointsResult PickPointsViaNx()
    {
        var res = new PickPointsResult();
        NXOpen.Session? session = NxRemoting.Session;
        NXOpen.UF.UFSession? uf = NxRemoting.Uf;
        if (session == null || uf == null)
        {
            res.Error = "NX 未连接";
            return res;
        }

        const int fromCustom = 1;   // UF_UI_FROM_CUSTOM
        const int lockSet = 5;      // UF_UI_LOCK_SET
        const int posReturned = 5;  // uc1616 返回 5 = 取得点

        int lockRc = uf.Ui.LockUgAccess(fromCustom);
        if (lockRc != lockSet)
        {
            res.Error = "NX 界面当前不能启动点对话框（LockUgAccess=" + lockRc + "）；请先关闭 NX 里其他活动对话框。";
            return res;
        }

        try
        {
            int[] mode = new int[] { 0, 0 };   // 0 = 显示捕捉点下拉，默认「自动判断点」
            double[] pt = new double[3];
            int rc = uf.Ui.PointSubfunction("选择模型点", mode, 0, pt);
            if (rc == posReturned)
            {
                res.Absolute.Add(new double[] { pt[0], pt[1], pt[2] });
            }
            else if (rc != 1 && rc != 2)       // 1=返回 2=取消；其它算异常
            {
                res.Error = "点对话框返回异常代码 " + rc;
            }
        }
        finally
        {
            try { uf.Ui.UnlockUgAccess(fromCustom); } catch { }
        }

        if (res.Error.Length > 0) return res;

        Part? work = session.Parts.Work;
        if (work == null)
        {
            res.Error = "NX 里没有工作部件";
            return res;
        }

        WorkpieceInfo info = WorkpieceReader.Read(session, work.CAMSetup, null);
        if (!info.HasMcs)
        {
            res.Error = "读不到 WORKPIECE 的 MCS，无法把点换算到 MCS Z：" + info.McsText;
            return res;
        }

        foreach (double[] a in res.Absolute)
            res.Mcs.Add(info.ToMcs(a[0], a[1], a[2]));
        return res;
    }

    /// <summary>用工序窗口的参数真正创建工序</summary>
    private async Task CreateFromOpWindow(ToolpathSettings? st, List<Tag[]>? cutSets,
                                          Tag blankTag, Tag checkTag,
                                          Tag[]? boundaryTags = null, Tag floorTag = default,
                                          Tag[]? trajectoryTags = null, Tag topTag = default)
    {
        if (st == null) return;
        if (_session == null) { Log("请先连接 NX。"); return; }
        if (_busy) return;

        (string typeName, string subtypeName) = MapOperationType(st.OperationType);
        Log($"工序窗口 -> 创建：名称={st.OperationName} 类型={st.OperationType} 刀具={st.ToolName}");

        SetBusy(true, "NX 状态：正在生成刀路 ...");

        NXOpen.Session session = _session;
        Tag body = _winBodyTag;
        List<Tag[]>? faces = cutSets;

        try
        {
            bool ok = await Task.Run(() =>
              {
                  Part? work = session.Parts.Work;
                  if (work == null) { Log("[失败] NX 里没有打开的部件"); return false; }

                  return OpCreate.OnPart(session, work, typeName, subtypeName, st.OperationName,
                     st.ToolName, st, body, Log, false, false, faces,
                     blankTag: blankTag, checkTag: checkTag,
                     boundaryTags: boundaryTags, floorTag: floorTag,
                     trajectoryTags: trajectoryTags, topTag: topTag);
              });

            if (!ok)
            {
                Log("[失败] 工序没有创建，已停止");
                string why = OpCreate.LastFailure;
                string msg = "工序没有创建成功。\n\n" +
                    (string.IsNullOrWhiteSpace(why) ? "" : "原因：" + why + "\n\n") +
                    "具体细节看 TRT 日志窗口最后几行。\n\n" +
                    "程序已停止，没有生成刀路。";
                MessageBox.Show(msg, "创建刀路失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Log($"[完成] 工序 {st.OperationName} 已创建" +
                  (faces != null && faces.Count > 0 ? $"（切削区域 {faces.Count} 个集）" : ""));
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

    // ================= 独立窗口 =================
    /// <summary>
    /// 打开独立窗口。同一个 key 只允许一个窗口，已开就激活它。
    /// 页面每次新建，随 Form 释放（不能复用主界面的缓存页面）。
    /// </summary>
    private void OpenWindow(string key)
    {
        try
        {
            OpenWindowCore(key);
        }
        catch (Exception ex)
        {
            Log($"[窗口错误] {key}: {ex.GetType().Name}: {ex.Message}");
            MessageBox.Show(
                $"打开窗口失败：\n\n{ex.GetType().Name}\n{ex.Message}\n\n{ex.StackTrace}",
                "TRT", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenWindowCore(string key)
    {
        if (key == "db") { OnOpenDbViewer(); return; }

        if (_windows.TryGetValue(key, out PageWindow? exist) && !exist.IsDisposed)
        {
            if (exist.WindowState == FormWindowState.Minimized)
                exist.WindowState = FormWindowState.Normal;

            exist.Activate();
            exist.BringToFront();
            return;
        }

        Control page;
        Size size;
        string title;
        Func<bool>? dirty = null;

        switch (key)
        {
            case "tools":
                page = BuildToolLibPage();
                size = new Size(1320, 700);
                title = "刀具库";
                dirty = () => _toolLibPage?.IsDirty ?? false;
                break;

            case "pockets":
                page = BuildPocketPage();
                size = new Size(940, 600);
                title = "刀槽库";
                dirty = () => _pocketPage?.IsDirty ?? false;
                break;

            case "tapstd":
                page = BuildTapStdPage();
                size = new Size(1120, 720);
                title = "丝锥标准（只读）";
                break;

            case "tapparam":
                page = BuildTapParamPage();
                size = new Size(1160, 620);
                title = "丝锥切削参数（只读）";
                break;

            default:
                return;
        }

        var win = new PageWindow(title, page, size, dirty);
        win.FormClosed += (_, _) =>
        {
            _windows.Remove(key);
            if (key == "tools") _toolLibPage = null;
            if (key == "pockets") _pocketPage = null;
            if (key == "tapstd") _tapStdPage = null;
            if (key == "tapparam") _tapParamPage = null;
        };

        _windows[key] = win;
        win.Show(this);

        Log($"打开窗口：{title}");
    }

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

    /// <summary>数据库浏览器入口页</summary>
    private Control BuildDbPage()
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.WindowBg };

        var title = new Label
        {
            Text = "数据库",
            Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new System.Drawing.Point(24, 20)
        };

        var info = new Label
        {
            Text = $"库：{ToolDb.DatabaseName}    实例：{ToolDb.InstanceName}",
            Font = new Font("Microsoft YaHei UI", 9F),
            ForeColor = Theme.TextMuted,
            AutoSize = true,
            Location = new System.Drawing.Point(26, 56)
        };

        var open = new Button
        {
            Text = "打开数据库浏览器",
            Size = new Size(180, 36),
            Location = new System.Drawing.Point(28, 96),
            Tag = "primary",
            UseVisualStyleBackColor = true
        };
        open.Click += (_, _) => OnOpenDbViewer();

        host.Controls.Add(title);
        host.Controls.Add(info);
        host.Controls.Add(open);
        return host;
    }

    private Control BuildPlaceholderPage(string key)
    {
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
        if (_btnDisconnect != null) _btnDisconnect.Enabled = !busy && _session != null;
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
    private void OnOpenDbViewer()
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

    /// <summary>
    /// 断开与 NX 的连接：只清 TRT 这边的状态，不动 NX 里的部件/工序。
    /// </summary>
    private void OnDisconnect(object? sender, EventArgs e)
    {
        if (_session == null) { Log("尚未连接 NX。"); return; }
        if (_busy) return;

        NxRemoting.Disconnect();
        _session = null;

        // 之前的选中/部件刀具都作废
        _selectedBodyTag = default;
        _partTools.Clear();
        Tp.SetBodyText("");
        Tp.SetFacesText("");

        // 工序窗口里的标签引用的是旧会话，一并关掉
        try
        {
            if (_opWindow != null && !_opWindow.IsDisposed) _opWindow.Close();
        }
        catch { }

        SetBusy(false);
        lblStatus.Text = "NX 状态：未连接";
        lblStatus.ForeColor = Color.DimGray;

        Log("[已断开] 已停止连接 NX（NX 里的部件不受影响）");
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
        FocusNxForPick();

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
            FocusTrTAfterPick();
        }
    }

    /// <summary>交互选择前把 NX 主窗口切到前台；找不到句柄只提示，不阻塞选择。</summary>
    private void FocusNxForPick()
    {
        IntPtr nx = NxWindowFocus.FindNxMainWindow(NxRemoting.Port);
        if (nx == IntPtr.Zero)
        {
            Log("  [提示] 找不到 NX 主窗口句柄，无法自动切到 NX；请手动点一下 NX 窗口。");
            return;
        }
        NxWindowFocus.BringToFront(nx);
    }

    /// <summary>交互选择结束后把 TRT 的工序窗口（或主窗口）切回前台。</summary>
    private void FocusTrTAfterPick()
    {
        try
        {
            if (_opWindow != null && _opWindow.Visible)
            {
                NxWindowFocus.BringToFront(_opWindow.Handle);
                _opWindow.Activate();
            }
            else
            {
                NxWindowFocus.BringToFront(this.Handle);
                Activate();
            }
        }
        catch { }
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
                if (!OpCreate.OnPart(session, work, typeName, subtypeName, st.OperationName, toolName, st, _selectedBodyTag, Log))
                    Log("[失败] " + OpCreate.LastFailure);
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
        // 2026-12-27：正式模板 TRT.prt，子类型（模板工序系统名）= FULL-FEATURED_MACHINING
        "全功能加工" => ("TRT", "FULL-FEATURED_MACHINING"),
        "曲面轮廓" => ("mill_contour", "AREA_MILL"),
        "孔铣" => ("mill_planar", "PLANAR_PROFILING"),
        _ => ("mill_planar", "PLANAR_MILL")
    };
}
