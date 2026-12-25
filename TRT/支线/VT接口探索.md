# 支线：NX → VERICUT 接口探索（"回忆"线）

> 这条线**不写进项目状态**（主线），单独记在这里。
> 起因：2026-12-25 用户给了 `TRT\Document\Tool\VT接口插件\` 这个包，问能不能给 DC2606 做/找接口。

## 1. 那个包里有什么（2026-12-25 看）

`TRT\Document\Tool\VT接口插件\`：**VERICUT ↔ NX 接口插件包**（CGTech 的 NX→VERICUT 接口，CAP 工具箱 Capful 2023-05 整理）

```
VT-NX+接口文件_NX10-DC2512.zip  33.7MB（解压后同下 171 项）
VT-NX+接口文件_NX10-DC2512\
  ├ VT-NX10-12\   VT-NX1847-2206\   VT-NX2212\   VT-NX2306-DC2512\   ← 四个 NX 版本适配
  ├ 界面预览.png   接口文件使用方法.png
  └ 两个空 txt
```

每个版本目录：
- `startup\cgtech.men` + `cgtverify.dll`（CGTech 的 NX→VT 接口对话框库，native C++，闭源）
  - 菜单：**工具 → VERICUT…（Ctrl+Alt+V）/ OPTIMIZER…（Ctrl+Alt+O）**
- `application\`：`cgtverify.dlg`（主对话框）、`cgtoptions.dlg`（接口配置）、`nxRes.local`（多语言字符串）、图标等
  - .dlg 是 zlib 压缩的 NX UIStyler 定义，解压后是文本（标题：NX Interface / Options）
- `nx_connect\`：`NX_Connect.exe`、`Server_CS.dll`（各 6.5KB，**.NET**）+ NXOpen dll
  - `Server_CS.dll` 是个 **NXOpen Remoting 服务**（`NXOpenRemotingService`：theSession/theUFSession/HttpChannel/port/事件）
    —— 和我们 TRT 的 `TrtNxServer.dll` 是同一个套路

**没有源码**：没有 .cs/.sln；`cgtverify.dll` 是 native 闭源；可读的只有 .men/.tbr/.local/.dlg（UIStyler 定义）以及两个小 .NET 程序（可反编译 IL）。

## 2. 本机现状

- 装了 VERICUT：`D:\Program Files\CGTech\VERICUT 9.4.2`、`Vericut 9.6`
  - 9.4.2 的 `windows64\nx`：NX_CR 到 **2206**
  - 9.6 的 `windows64\nx`：NX_CR_2212、2306、2312、2406、**2412**
- 已有用户环境变量：`CGTECH_INSTALL=D:\Program Files\CGTech\Vericut 9.6`、`CGTECH_PRODUCTS=...\windows64`、`LSHOST=LAPTOP-S1NQSKEU`
- CAP 工具箱已装（`D:\Program Files\CAP Tools`，v4.7 在跑）；它 exe 里的 NX 版本列表到 **NX2512**（没有 2606）
- 本地 CAP 包最新：**VT-NX2306-DC2512**

## 3. 网上查的（2026-12-26 00:00）

- 没找到开源的 NX→VERICUT 接口源码（CGTech NXV 是 licensed commercial）
- 论坛（ugnx.net）提到 CAP 的 **NX_CR_2506**，有人分享 `NX-VT9.6接口文件.zip`（百度盘 提取码 tu6b）
- VERICUT 最新 9.7 / 9.7.1（有 NX/NXV 相关更新）—— 是否已带 NX2606 未确认
- 结论：**截至查时没有现成的 DC2606 接口**

## 4. 尝试：DC2512 接口挂到 NX 2606（进行中）

思路：把 CAP 的 `VT-NX2306-DC2512` 拷到 `E:\VT_test\NX_CR_2512`，设用户环境变量
`UGII_VENDOR_DIR=E:\VT_test\NX_CR_2512`，启动 NX 看菜单/对话框是否加载。

- 原 `UGII_VENDOR_DIR`：**无**（未设）
- 设好后：`UGII_VENDOR_DIR = E:\VT_test\NX_CR_2512`
- 启动方式：桌面快捷方式 `Designcenter 2606.lnk` → `D:\Program Files\Siemens\Designcenter2606\NXBIN\ugraf.exe -nx`
- 回退：删掉用户环境变量 `UGII_VENDOR_DIR` 即可

**结果**：**未实测** —— 环境变量设好后用户决定**不试了，等 CAP 工具箱作者更新**（DC2606 接口）。
已把 `UGII_VENDOR_DIR` 删掉（恢复原来的“未设”状态）；试验用的拷贝仍在 `E:\VT_test\NX_CR_2512`（54MB，可删）。
若以后要试：再设 `UGII_VENDOR_DIR=E:\VT_test\NX_CR_2512` → 启动 NX → 看「工具 → VERICUT…」（Ctrl+Alt+V）。

## 5. 若 2512 接口在 2606 上不行，下一步

1. 问 CAP 作者（QQ 频道 https://pd.qq.com/s/g7l4turr1）有没有 NX2606 接口
2. 看 VERICUT 9.7 的接口文件里有没有 NX_CR_2606
3. 自研（TRT 已经具备 NXOpen/Remoting/WinForms 外挂/后处理调用等底子）
   - 需要弄清 VERICUT 侧要什么：`windows64\nx\NX_CR_2412` + `windows64\commands\nx_cr_2412.bat` 里可见
     `CGTECH_NXV_PROJTEMPLATE`（.vcproject 项目模板）、`UGII_CAM_LIBRARY_TOOL_GRAPHICS_PATH` 等
   - VERICUT 文档：https://help.vericut.com/converters_and_interfaces/siemens_nx_to_vericut_interface_nxv
