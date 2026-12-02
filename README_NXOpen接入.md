# TRT — NXOpen 接入说明

## 结论

已接通。`net10.0` 项目可以直接引用 NX 2606 的 **NET Core 版** NXOpen，
并成功连上正在运行的 NX（实测版本 v2606.0.0.6001）。

## 关键坑（这几条最容易被卡住）

### 1. 要用 `managed_core`，不是 `managed`

NX 2606 装了两套 NXOpen：

| 目录 | 运行时 | 谁能用 |
|---|---|---|
| `NXBIN\managed\` | .NET Framework（含 `mscorlib`） | net48 项目 |
| **`NXBIN\managed_core\`** | **.NET Core / net10.0** | **本项目用这个** |

`managed_core` 里 `run_dotnet_core_nxopen.runtimeconfig.json` 写着：

```json
"tfm": "net10.0",
"framework": { "name": "Microsoft.NETCore.App", "version": "10.0.0" }
```

所以项目必须保持 `net10.0`。引用 `managed` 那套会直接不兼容。

### 2. `LangVersion` 不能写 15

项目原来写的是 `<LangVersion>15</LangVersion>` → 报 `CS1617: /langversion 的选项"15"无效`。
**.NET 10 对应 C# 14**，已改成 `latest`。

### 3. 独立运行要准备 NX 原生环境

报错：
```
Unable to load DLL 'libuginit' or one of its dependencies
```

因为独立 exe 的 DLL 搜索路径里没有 `NXBIN`。
已由 `NxEnvironment.Ensure()` 处理：设置 `UGII_BASE_DIR`、往 `PATH` 加 `NXBIN`、调用 `SetDllDirectory`。

### 4. `Session.GetSession()` 在 NX 没运行时会启动整个 NX

不是卡死，是在启动 NX（几分钟，还可能因许可失败）。
建议：**先手动开 NX 并打开部件，再运行本程序**。

## 文件

| 文件 | 说明 |
|---|---|
| `TRT.csproj` | 加了 `NXRoot` 属性 + 4 个 NXOpen 引用（指向 `managed_core`） |
| `Program.cs` | 接入测试：打印环境 → 连接 NX → 打印当前部件 |
| `NxEnvironment.cs` | 启动时准备 NX 原生运行时环境 |

## csproj 关键片段

```xml
<PropertyGroup>
    <NXRoot Condition="'$(NXRoot)' == ''">D:\Program Files\Siemens\Designcenter2606</NXRoot>
    <NXManagedCore>$(NXRoot)\NXBIN\managed_core</NXManagedCore>
</PropertyGroup>

<ItemGroup>
    <Reference Include="NXOpen">
        <HintPath>$(NXManagedCore)\NXOpen.dll</HintPath>
        <Private>true</Private>
    </Reference>
    <!-- NXOpen.UF / NXOpen.Utilities / NXOpenUI 同理 -->
</ItemGroup>
```

换机器时：设环境变量 `NX_ROOT`，或在 csproj 里改默认值。

## 运行

```powershell
# 只验证环境准备，不去连接 NX（不会启动 NX）
TRT.exe --no-connect

# 完整连接（需 NX 已运行）
TRT.exe
```

当前输出：

```
NXOpen 程序集 : ...\bin\Debug\net10.0\NXOpen.dll
程序集版本    : 2606.0.0.0
运行时        : .NET 10.0.14
NX_ROOT       : D:\Program Files\Siemens\Designcenter2606
NX (ugraf.exe) 是否在运行: 是

正在连接 NX ...
[结果] 已连接 NX，但当前没有打开的部件
NX 版本: v2606.0.0.6001
```

> 「没有打开的部件」是因为 NX 里还没开零件。开一个部件后再跑，
> 就会打印 `当前部件: xxx.prt`。

## 下一步

`Session.GetSession()` 通了，剩下的就是按业务写代码：

```csharp
Session session = Session.GetSession();
Part work = session.Parts.Work;      // 当前部件
// 例：读装配结构
foreach (Component c in work.ComponentAssembly.RootComponent.GetChildren()) { ... }
```
