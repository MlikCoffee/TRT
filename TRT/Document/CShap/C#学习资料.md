# C# 学习资料清单（给 TRT 项目用）

> 整理日期：2026-12-20
> 面向：NX/UG CAM 工程师学 C#，用于读/改 TRT 的 C# 代码（.NET Framework 4.8 + WinForms）
> 所有链接当时都 curl 过，返回 200。

## 0. 手上已有的

| 文件 | 说明 |
|---|---|
| `dotnet-csharp.pdf`（本目录，1522 页） | Microsoft Learn C# 文档合订本 —— **当字典查**，不要从头读 |
| `NXOpen.xml` | NX 安装目录 `NXBIN\managed\NXOpen.xml`（约 58MB），NXOpen 所有类/方法注释；VS 里搜 |
| `SampleNXOpenApplications\DotNet\` | NX 自带 C# 示例（在 `TRT\Document\` 下） |

## 1. 官方免费入门（先学这个，中文，交互式）

| 资料 | 链接 |
|---|---|
| 编写第一个 C# 代码 | https://learn.microsoft.com/zh-cn/training/modules/csharp-write-first/ |
| C# 学习路径（入门系列） | https://learn.microsoft.com/zh-cn/training/paths/get-started-c-sharp-part-1/ |
| C# 导览 | https://learn.microsoft.com/zh-cn/dotnet/csharp/tour-of-csharp/ |
| C# 文档首页 | https://learn.microsoft.com/zh-cn/dotnet/csharp/ |

## 2. 语法速查 + 练习

- 菜鸟教程 C#：https://www.runoob.com/csharp/csharp-tutorial.html （中文，语法速查）
- Exercism C#：https://exercism.org/tracks/csharp （免费练习，英文题）

## 3. 书（中文版，想系统学再看）

| 书 | 定位 |
|---|---|
| 《C# 图解教程》（第 5 版） | 入门首选：图多、直白 |
| 《C# 入门经典》 | 全面，从零到进阶 |
| 《C# in Depth》 / 《CLR via C#》 | 进阶 / 原理（以后再看） |
| 《Effective C#》 | 50 条写得更讲究的建议 |

## 4. TRT 里用到的具体知识

| 内容 | 官方文档 |
|---|---|
| 反射（`GetProperty` / `Invoke` / `GetMethod`） | https://learn.microsoft.com/zh-cn/dotnet/csharp/advanced-topics/reflection-and-attributes/ |
| async / await（`Task.Run`、`CreateFromOpWindow`） | https://learn.microsoft.com/zh-cn/dotnet/csharp/asynchronous-programming/ |
| LINQ（`.Select(...).ToArray()`） | https://learn.microsoft.com/zh-cn/dotnet/csharp/linq/ |
| WinForms（TRT 界面） | https://learn.microsoft.com/zh-cn/dotnet/desktop/winforms/ |
| WinForms 第一个窗体应用 | https://learn.microsoft.com/zh-cn/dotnet/desktop/winforms/get-started/create-app-visual-studio |
| .NET API 浏览器（查 `string`/`File`/`List<T>`） | https://learn.microsoft.com/zh-cn/dotnet/api/ |

## 5. NXOpen / NX 二次开发

- `NXOpen.xml`（本地，`NXBIN\managed\NXOpen.xml`）：搜类名 / 方法名看注释
- `TRT\Document\SampleNXOpenApplications\DotNet\`（本地示例）
- 西门子 NXOpen .NET Reference（在线）
- 国内：UG爱好者 ugsnx.com、CSDN、博客园（搜 NXOpen C#）

---

## 闲时学习计划（建议）

```
第 1~2 天   Learn「编写第一个 C# 代码」+「C# 导览」
第 3~5 天   类型/条件/循环/方法/数组/List/LINQ 基础 → 菜鸟教程当速查
第 6~8 天   类/对象/继承/接口 → 对照 TRT 的 ToolDef.cs、ToolResolver.cs
第 9~10 天  委托/事件 + async/await → 看 OperationWindow.cs 事件、MainForm 的 async
第 11~12 天 反射 → 看 OpCreate.cs 的 GetProp / SetEnumProp
第 13~14 天 WinForms → 改个 TRT 小功能
```
