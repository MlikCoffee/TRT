# AGENTS.md — TRT 项目 Agent 约定

> 本文件是**所有 Agent（不管是谁、哪个工具）在本仓库干活时的硬规矩**。
> 与 `TRT\项目状态.md` / `TRT\待做.md` / `TRT\核心信息.md` 冲突时，以那三份为准（本文件只做索引 + 铁律）。
> 用户 2027-01-01 明确要求：这些约定对**其他 Agent 同样生效**，照着做。

## 0. 项目一句话

给 NX 新手用的刀路工具 + 刀轨分析器（TRT = Trajectory）。用户是 NX/UG CAM 专家（SINUMERIK 828D + 三菱）。
项目根 `E:\APP\TRTrajectory\TRT1`；GitHub `MlikCoffee/TRT.git`，分支 `main`。

## 1. 开工前必读（顺序固定）

1. `TRT\项目状态.md` —— 当前状态 + **我们的记忆（用户偏好与协作约定）**；新会话先读这个。
2. `TRT\待做.md` —— 当前任务、待确认项。
3. `TRT\核心信息.md` —— 踩过的坑、核心 API/代码位置、目录作用、命令、测试环境。

## 2. 铁律（必须遵守）

### 2.1 实机验证
- **改完必须实机验证**（NX 2606 独立测试实例 + 探针），不接受「应该可以」「理论上没问题」；先查日志再动手，不靠猜。
- **没验证就在交付里明确写「未验证」**，不要含糊。
- **NX API 语义不要猜**：先查 `核心信息.md`，再写探针实测；最有效的手段是**请用户录 journal**（用户是 NX 专家）。
- NX 提交会规范化部分字段（例如平面铣边界集 `Plane` 读回 Z 不可靠）→ 判据要用**实际刀轨**（层数/长度/链数），不要只看读回值。

### 2.2 编译与提交
- 每次改动后编译：`TRT`（net48）、`UdopTest`、`TrtEngine`、`TrtEngineTests`。
- **改动先本地 `git commit`，不急着推送**；用户很久没回复时才由 Agent 后台推送。
- **推送失败不要原地等待/循环重试**：失败一次就把原因和 ahead 状态告诉用户并记录下来，继续别的事；下次/用户要求时再推，不重复提交、不强推；成功后核对 `git status -sb` / `git log -1 origin/main`。
- 推送需走代理时先确认 `127.0.0.1:7890` 在监听：`git -c http.proxy=http://127.0.0.1:7890 -c https.proxy=http://127.0.0.1:7890 push origin main`（用户 2027-01-01 说下次推送他自己开代理）。

### 2.3 测试与清理（用户 2027-01-01 明确要求，所有 Agent 照做）
- 测试件放项目 `Test\`（**不放** `%TEMP%`）；原始件 `Test\Test1_ui.prt` 是所有自动测试的源件，**不得删/改**。
- **跑完后台测试一定要清理，只留重要的**：
  - `Test\` 长期只保留：`Test1_ui.prt` + `start_nx_probe.bat` + `start_nx_trt.bat` + `Results\` 里的结果证据 txt；
  - **测试副本（.prt）与控制台/过程日志（.log / console*.txt）用完即删**，不要堆在目录里；
  - 删除走**回收站**（`mavis-trash`），不永久删除；
  - 证据改名归档到 `Test\Results\` 后，**同步更新文档里的路径引用**。
- **测试 NX 用完即关**；不动用户自己的 NX（4567）。

### 2.4 文档
- 文档三件套分工：**状态/记忆 → `项目状态.md`；任务 → `待做.md`；坑与稳定知识 → `核心信息.md`**；旧历史进 `Archive`。
- `项目状态.md` 保持短小（新内容按「状态/记忆、核心信息、待做」分类），**不要再写回几千行**。
- 重大实测/决定要写文档；**改了大文档用小范围精确替换**，别整篇重写。
- 行尾历史混杂（有的 CRLF 有的 LF）：**禁用 `dotnet format whitespace`**（它会把 CRLF 转 LF，造成整文件假 diff）；改完用 `git ls-files --eol` 核对。

### 2.5 边界
- **可以直接做**：修 bug、UI 细节、代码实现、文档更新、快照/清理临时文件。
- **不擅自**：改项目结构、装软件、做架构决策；项目不稳定时不加功能。
- **重大决策先共议**：架构改动、数据模型/表结构、增删功能模块、引入第三方库、影响部署方式的变化。
- 不要在代码里写入或打印密钥。
- 用户历史偏好：交付物/资料按日期命名文件夹归档；**不要删除用户的原始资料**。

### 2.6 与用户协作
- 中文、简短直接；成本不是主要顾虑，但**重要的事要说清楚，宁可详细不要含糊**。
- 用户通常晚上工作、精力有限 → 偏好「能立刻看到效果」的小步改动；大改动先讨论清楚。
- **API 不清楚时最有效的做法是请用户录 journal**（不要自己瞎猜 NX 语义）。
- 操控电脑（CUA）：用户操作时看不到 Agent 的实时反馈 → **开始连续操作前先发完整操作单**（目标/步骤/是否需要用户聚焦/预计多久/需要用户做什么），等确认再动手；一次交接只请用户把 NX 切前台一次；中途遇阻先停下再一次性报告。

## 3. 常用命令（项目根执行）

```powershell
# 编译
dotnet build TRT\TRT.csproj -c Debug
dotnet build UdopTest\UdopTest.csproj -c Debug
dotnet build TrtEngine\TrtEngine.csproj -c Debug

# 引擎单测（无 NX，44 项）
dotnet run --project TrtEngineTests\TrtEngineTests.csproj -c Debug

# 探针 / 验收（先复制 Test1_ui.prt 成副本再跑；结果写 Test\Results\）
$env:TRT_NX_PORT='4568'
TRT\bin\Debug\net48\TRT.exe --probe-radial-prod <副本.prt>
TRT\bin\Debug\net48\TRT.exe --test-v1|--test-v15|--test-v3|--test-native-nc <副本.prt>
TRT\bin\Debug\net48\TRT.exe --probe-layers|--probe-toolside|--probe-edit-existing|--probe-zterm|--probe-radial <副本.prt>
```

- **端口口径**：4567 = 用户自己的 NX（TRT 客户端默认连）；4568 = 独立测试 NX（跑 CLI 时 `TRT.exe` 也要带 `TRT_NX_PORT=4568`）。
- **启动脚本**：`Test\start_nx_probe.bat`（测试 NX 4568 + 生产 UDOP）、`Test\start_nx_trt.bat`（用户 NX 4567 + 模板 env）。两者只对子进程设环境变量，**不改系统环境**；**必须是纯 ASCII**（中文注释会被 cmd 按 GBK 读成乱码报错）。
- **改了 `UdopTest` 必须重启 NX**（进程内已加载的旧 DLL 不会自动换）—— 用户自己的 NX 也一样。
- 探针会**保存/关闭部件**，只对 `Test\` 里的副本跑，绝不动 `Test1_ui.prt`。

## 4. 目录速查

| 路径 | 作用 |
|---|---|
| `TRT\` | 生产 TRT 主程序（UI + NX 侧 `Nx\` + 探针 `Diagnostics\`） |
| `TrtEngine\` | 纯算法类库（net48/x64，仅 BCL，不引用 NXOpen/WinForms、不做文件 I/O）；TRT 与 UDOP 共用 |
| `UdopTest\` | NX 内 UDOP（生产 `TRT_UdopTest.dll`），读工序属性 → 调引擎 → 写 UF Path |
| `TrtEngineTests\` | 无 NX 引擎单测（无 NuGet） |
| `TrtBlockUiPrototype\` | 已验收的 Block Styler 原型，**保留但不再扩展** |
| `TRT\Document\Record\` | 用户录的 journal（UTF-16，读时 `Encoding.Unicode`） |
| `TRT\Picture\Screennshot\` | 截图归档（目录名两个 n，用户原命名，不要改） |
| `Test\` | 本地测试区（gitignore）；结构见 §2.3 |

## 5. 维护规则

新决定写进 `项目状态.md`（或对应主题文档）并更新日期；任务写 `待做.md`；坑和稳定知识写 `核心信息.md`；旧内容只进 `Archive`。