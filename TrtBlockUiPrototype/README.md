# TRT Block UI Prototype（实验，不属于生产构建）

目的：验证两件事，不改 TRT/UDOP 生产代码。

1. **Block UI Styler 对话框能否在 NX 里显示并选边**（NX 内部插件，`文件 → 执行 → NX Open`）。
2. **UDOP 的「用户参数」回调能否弹出同一个 Block Styler 对话框**；以及选边 → 写工序属性 → 手动点「生成」（UDOP 读属性）这条链能否走通。

## 已验证结果（2026-12-28 00:15，NX 2606 实机）

- **测试 A 通过**：`文件 → 执行 → NX Open` 能显示 Block Styler 对话框并选边；选 110mm 边 → 写 `TRT_TRAJ_COUNT=1`、`TRT_TRAJ_0=[105,105;105,-5]`；插件正常返回（无错误框）；手动点「生成」后 `TRT_TRAJ_TEST` 长度 **110**、状态 **Repost**。
- **测试 B 通过（关键）**：工序「用户参数」触发了 `purpose=UserParams`，同一 Block Styler 对话框成功弹出；选 2 条 110mm 边 → `TRT_TRAJ_COUNT=2`、`TRT_TRAJ_0=[105,105;105,-5]`、`TRT_TRAJ_1=[-5,105;-5,-5]`；关闭工序对话框后点「生成」→ 长度 **375.5635**、状态 **Repost**（110 + 155.5635 段间直线 + 110）。
- **不再出现 `ThreadAbortException`**：第一版把 `CAMSetup.GenerateToolPath` 放在插件 `Main` 中同步调用时，UDOP 其实已经生成成功（110 / Repost），但 NX 在 `文件 → 执行 → NX Open` 的用户出口线程里抛 `ThreadAbortException`。改成插件只写属性、由工序「生成」按钮触发后，问题消失。
- 新增几何组数 = 0；生产 UDOP 日志无新增记录，确认走的是本原型 UDOP。

## 这个 DLL 里有什么

- `TrajEditor.dlx`：从官方 `SelectionExample.dlx` 裁剪出来的最小对话框，只剩一个 `edge_select0`（Curve Collector，选边/曲线）选择块；标题「全功能加工 · 轨迹边（原型）」。
- `TrajEditorDialog.cs`：BlockDialog 包装；确定后把选中的边用 `UF_MODL_ask_curve_points(ctol=0.05, atol=0.1, stol=0)` 离散成点列，写到目标工序属性：
  - `TRT_TRAJ_COUNT`（Integer）
  - `TRT_TRAJ_0..N`（String，`"x,y;x,y;..."`，绝对坐标，4 位小数，只存 XY）
  - `TRT_TRAJ_INFO`（String，原型标记）
  - **不建 MILL_BND / MILL_AREA 几何组**。
- `Program.cs`：NX 插件入口（`Main`）；对话框确定后**只写属性、正常返回，不自动生成**。
  原因：从 `文件 → 执行 → NX Open` 的 user exit 里同步调用 `CAMSetup.GenerateToolPath`，NX 在生成完成后会中止这个临时线程并抛 `ThreadAbortException`（实测刀路已经生成成功，但 NX 会弹错误框）。改为由用户在工序里点「生成」，避免这个线程问题。
- `UdopEntry.cs`：同一 DLL 里的**实验 UDOP**：
  - `UserParams`：显示同一个 Block Styler 对话框（不在这里触发重新生成）；
  - `Generate`：从工序属性 `TRT_TRAJ_*` 读点列，按切削层 Z 生成轨迹；没有属性时退回原来的 `TRT_LEN/STEP/PASSES` 试验线。
- 输出：`bin\Designcenter2606\TrtBlockUiPrototype.dll`（已用 SignDotNet 签名）、`TrajEditor.dlx`、`TrtBlockUiPrototype.log`。

## 构建

```powershell
cd E:\APP\TRTrajectory\TRT1\TrtBlockUiPrototype
dotnet build -c Designcenter2606
```

构建后签名由 csproj 里的 `SignProgram` 自动完成。若修改了 `.dlx` 或 `.cs`，重新构建即可。

> 如果当前有 NX 在运行，`bin\Designcenter2606\TrtBlockUiPrototype.dll` 会被占用，直接构建会报 `MSB3027/MSB3021`。此时可以构建到暂存目录（`run_nx_prototype.bat` 会在检测到没有 NX 后自动同步到运行目录）：
>
> ```powershell
> dotnet build -c Designcenter2606 "-p:OutDir=E:\APP\TRTrajectory\TRT1\TrtBlockUiPrototype\bin\Designcenter2606_next\"
> ```

## 测试前

- **关闭所有 NX 和 TRT**；任务管理器里确认已经没有 `ugraf.exe`。新版 bat 检测到已有 `ugraf.exe` 会直接提示并退出。
- **只在 bat 新打开的 NX 里测试**；不要用之前已经开着的 NX——旧 NX 进程里的 `TRT_UDOP` 仍指向生产 UDOP，插件虽然能弹窗，但生成和「用户参数」不会走原型。
- 测试件已放在项目 **`E:\APP\TRTrajectory\TRT1\Test\Test1_ui.prt`**（`Test/` 已被 `.gitignore` 忽略，不进仓库）；bat 启动时会自动打开它。里面保留着测试后的状态：`TRT_TRAJ_TEST` 有 2 段边属性、刀轨 375.5635。
- 运行：

```text
E:\APP\TRTrajectory\TRT1\TrtBlockUiPrototype\run_nx_prototype.bat
```

这个 bat 只对**它新启动的 NX 进程**设置：

```text
TRT_UDOP = E:\APP\TRTrajectory\TRT1\TrtBlockUiPrototype\bin\Designcenter2606\TrtBlockUiPrototype.dll
UGII_CAM_TEMPLATE_SET_DIR / UGII_CAM_TEMPLATE_PART_METRIC_DIR / UGII_CAM_DEFAULT_TYPE_TEMPLATE = 项目模板目录
TRT_TEST_PART = E:\APP\TRTrajectory\TRT1\Test\Test1_ui.prt（存在时自动打开）
```

不改系统/用户环境变量；NX 默认端口 4567（TrtNxServer 仍会自动加载）。测完正常重开 NX（不跑 bat）就回到生产 UDOP。

- 项目测试件：`E:\APP\TRTrajectory\TRT1\Test\Test1_ui.prt`（原 `%TEMP%\TRT_UI_TEST\Test1_ui.prt` 已迁入；临时目录已清理）。以后测试副本统一放项目 `Test\`；只有临时缓存/构建中间产物才用 `%TEMP%`。
- 目标工序解析顺序（日志会写 `target=... resolvedBy=...`）：
  1. UDOP `operName`（UserParams 路由固定是当前工序）；
  2. 环境变量 `TRT_PROTO_OP`（可在 bat 里放开注释 `set "TRT_PROTO_OP=TRT_OP_9"`）；
  3. `CAMSetup.GetCamExitObject()`（若是 MillUserDefined）；
  4. 最后一个 MillUserDefined 工序。
- 日志：`bin\Designcenter2606\TrtBlockUiPrototype.log`。

## 测试 A：插件 + 选边 + 手动生成

1. NX 里 `文件 → 执行 → NX Open`，选 `bin\Designcenter2606\TrtBlockUiPrototype.dll`。
2. 应弹出对话框「全功能加工 · 轨迹边（原型）」，里面只有一行「轨迹边（边/曲线）」选择块。
3. 选 1–2 条边/曲线，点确定。插件只写属性并返回，**不会自动生成**（避免 NX user exit 线程被中止的报错）。
4. 回到工序导航器，右键目标工序 →「生成」（或双击工序 → 点「生成」）。
5. 观察：
   - 对话框关闭，不应弹出错误框；此时刀路还是上一次的。
   - 手动点「生成」后，因为 bat 里 `TRT_UDOP` 指向原型 DLL，原型 UDOP 会读属性生成新刀路。
   - 日志出现：
     - `===== Plugin entry (File > Execute > NX Open) =====`
     - `pid=... TRT_UDOP=...\TrtBlockUiPrototype.dll TRT_PROTO_OP=...`（**关键**：这里必须是原型 DLL 的路径；若是 `TRT_UdopTest.dll` 说明测到了旧 NX）
     - `target=... resolvedBy=...`
     - `edge 1: Edge #... len=... -> N pts`
     - `attributes written: TRT_TRAJ_COUNT=... TRT_TRAJ_0.len=...`
     - `Plugin done: attributes written for op=...; NOT auto-regenerating ...`
     - 手动点生成后：`UDOP entry: ... purpose=Generate ...`、`UDOP Generate: 已生成 ...`
     - `UDOP Generate: 已生成 ... 层 × ... 条轨迹边（... 点）... (轨迹边: 工序属性 TRT_TRAJ_COUNT=...)`（来自原型 UDOP；生产 UDOP 日志 `UdopTest\bin\Debug\net48\TRT_UdopTest.log` 不应再新增 `MILL_BND=...` 的记录）
   - 工序属性里能看到 `TRT_TRAJ_COUNT` / `TRT_TRAJ_0` / `TRT_TRAJ_INFO`。
   - 刀路应按所选边在切削层 Z 上铺出（Z 由工序原有 `TRT_Z_MODE/TRT_Z_VALUES` 等决定，默认 0）。
   - 只选一条 100mm 的边时，生成后的刀轨长度应约为 `100`（或 110 等所选边长度）；如果仍是旧的两条边 `341.4214`，说明原型 UDOP 没有被调用（多半是测到了旧 NX）。当前已实测：选 110mm 边 → `TRT_TRAJ_TEST` 长度 `110`、状态 `Repost`。

## 测试 B：UDOP「用户参数」里弹 Block Styler

1. 在这个 NX 里打开目标「全功能加工」工序的对话框（双击工序）。
2. 点「用户参数」。
3. 观察：
   - 期望弹出同一个 Block Styler 对话框；日志出现 `UDOP UserParams entered: op=...`、`----- Show start -----`、`target=...`、`Show end: accepted=True ...`。
   - 若弹不出来：NX 可能报错或只显示我们弹出的错误消息框；日志会写 `UDOP UserParams dialog ERR: ...`。请把日志那几行发我。
4. 选边、确定（只写属性，不在这里生成）；关闭工序对话框，再点「生成」。
5. 观察：日志 `UDOP Generate: 已生成 ... 条轨迹边 ... (轨迹边: 工序属性 TRT_TRAJ_COUNT=...)`，刀路按所选边更新。

> 如果 A 能弹、B 不能弹：说明 Block Styler 可用，但不能从 UDOP 的 UserParams 回调里直接显示；改用 NX 菜单/工具栏命令（插件）即可。

## 已知限制（原型）

- 对话框只有「轨迹边」一个选择块；切削模式、步距、切削层、非切削移动、切削区域等还没进对话框（下一步再做）。
- 选边只存**点列快照**，不关联原边；重新打开部件后对话框里不会回填之前的选边（要重新选）。属性里只有点列，不是原生 `PartBoundary`。
- 插件入口不自动生成；需要手动点「生成」。重新生成会重新调用 UDOP；如果之后在 NX 的 Tool Path Editor 里手动改过刀轨，再重新生成可能会覆盖手动编辑（这一点之前已提示，原型未测）。
- 目标工序若是之前测试留下的 `MILL_BND_n` 下的旧工序，原型不关心它的父组；它只读工序属性。
- 本目录是实验插件，不改生产 `TRT`、`UdopTest` 代码，也不改安装目录的模板屏蔽状态。

## 反馈给开发时请提供

1. `bin\Designcenter2606\TrtBlockUiPrototype.log` 全文（或最后 30 行）；
2. 测试 A/B 各自是否弹出了对话框、是否写入了属性、刀路是否变化；
3. 若有 NX 报错/异常，也请把弹窗文字或日志发我。
