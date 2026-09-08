# AutoActions — 简体中文文档

[English](README.md) | **简体中文** | [繁體中文](README.zh-TW.md)

> **汉化版说明**
> 本仓库是 [Codectory/AutoActions](https://github.com/Codectory/AutoActions) 的 fork,由 Squarelan 于 2026-07-21 添加简体中文(zh-Hans)与繁体中文(zh-Hant)界面翻译。原始版权归 Heiko Thome (Codectory) 所有,继续以 **GNU GPL v3** 授权。

---

## 简介

AutoActions 让你创建包含多个动作的**配置**。你可以更改显示器设置、设置默认音频设备,或启动任意脚本和程序。

为应用程序分配配置后,AutoActions 会监控该应用,并在对应事件触发时自动执行配置中的动作。

## 1.11.0 源码与升级说明

- 界面使用 **WPF + .NET 10 + WPF-UI 4.3.0**，采用 Fluent 风格、标准 Windows 字体层级和托盘菜单，**并非原生 WinUI 3**。新升级器提供图形进度、错误详情及显式 `--headless` 入口。
- x64/x86 自包含发布包自带 .NET 10 运行时；源码构建与隔离测试的额外要求见下文。不要把 1.10.2 的 .NET Framework 4.8 要求套用于 1.11.0，也不能据此承诺兼容旧版支持的所有 Windows 版本。
- 下载以本 fork 的 [Releases](https://github.com/Squarelan/AutoActions/releases) 实际资产为准；本文中的本地验证记录不表示 1.11.0 Release 已发布。

**从 1.10.2 首次升级前，先独立备份安装目录和用户配置。** 首次仍运行 1.10.2 自带的旧升级器，没有新升级器的事务回滚保障。新包根目录的 `UpdateData.json` 提供 **14 项精确根文件清理名单**（13 个旧依赖及旧控制清单），不是删空安装目录；用户配置、日志、备份和未知自定义文件应保留。

旧 1.10.2 升级器的完整下载、安装、重启端到端流程**尚未实跑**；新升级器的隔离图形入口已搭配无害程序实跑。已记录的 Release 回归为 **x64 183/183、x86 183/183**；首轮 x86 的 **3 项前台句柄不变断言失败**仍保留，未放宽断言，独立窗口 9/9 与完整复核 183/183 后通过。详见 [字体、托盘与清理兼容性](docs/verification/2026-09-08-font-tray-upgrade.md) 和 [新升级器验证及边界](docs/verification/2026-09-09-updater-ui.md)。本地验证产物不随源码发布，这些记录不能替代真实设备、用户网络或旧升级器端到端验收。

---

## 功能

### 开机自启
AutoActions 会在当前用户登录后自动启动。

### 配置
创建包含多个动作的配置,动作可在以下应用事件时触发:
- **已启动** — 应用程序开始运行
- **已关闭** — 应用程序退出
- **获得焦点** — 应用程序成为前台窗口
- **失去焦点** — 应用程序离开前台

### 配置动作类型

#### 显示器动作
切换 HDR、更改分辨率、刷新率和色深。

#### 音频动作
更改默认播放或录音设备。

#### 运行/关闭程序动作
按需运行任意程序或脚本,或强制关闭正在运行的进程。

#### 引用动作
引用已有的配置,方便复用。

### 应用程序分配
可将同一个配置分配给多个不同的应用程序。

### 快捷动作
创建动作快捷方式,可在状态视图或托盘菜单中快速访问。

### 兼容性模式(重启)
部分游戏(如《赛博朋克 2077》)要求 HDR 在游戏启动**前**就已在 Windows 中开启才能在游戏内显示 HDR 选项。开启兼容性模式后,AutoActions 会在首次检测到该应用时先关闭进程、启用 HDR,再重新启动它。

### 按显示器控制
可选择哪些显示器由 AutoActions 控制。

---

## 截图

以下为上游 1.9.6 的历史截图，仅说明基本功能，不代表 1.11.0 的 Fluent 界面。

![状态界面](https://raw.github.com/Codectory/AutoActions/main/Screenshots/Status_1-9-6.png)

![配置界面](https://raw.github.com/Codectory/AutoActions/main/Screenshots/Profiles_1-9-6.png)

![应用程序界面](https://raw.github.com/Codectory/AutoActions/main/Screenshots/Applications_1-9-6.png)

![显示器界面](https://raw.github.com/Codectory/AutoActions/main/Screenshots/Monitors_1-9-6.png)

![设置界面](https://raw.github.com/Codectory/AutoActions/main/Screenshots/Settings_1-9-6.png)

---

## 语言支持

本 fork 在原版英文和德文基础上新增:
- **简体中文(zh-Hans)** — 中国大陆，随系统区域自动加载
- **繁体中文(zh-Hant)** — 台湾/香港，随系统区域自动加载

无需手动切换，Windows 系统语言为中文时自动生效。

---

## 许可证

本项目以 [GNU 通用公共许可证 v3.0](LICENSE) 授权。
原始版权 © Heiko Thome / Codectory。


## 开发与验证（.NET 10）

当前源码目标为 `net10.0-windows10.0.19041.0`，需要 Windows、.NET 10 SDK 和 PowerShell 7。仓库的 `global.json` 允许使用已安装的 .NET 10 稳定功能版本。

运行隔离回归测试：

```powershell
pwsh -NoProfile -File .\scripts\run_verification.ps1 -Platforms x64
```

在 PowerShell 中验证两个架构和配置：

```powershell
.\scripts\run_verification.ps1 -Platforms x64,x86 -Configurations Debug,Release
```

- 测试可以挂载自有 WPF 夹具窗口，但不启动真实 AutoActions.App、不切换真实 HDR/音频，也不结束用户的应用；进程相关测试只操作独立命名的测试夹具。
- 测试会创建临时构建目录并输出 `verification.json` 和各配置的 `regression.log`；没有新增测试框架或 NuGet 依赖。
- x86 测试运行需要 x86 .NET 10 Desktop Runtime；只有编译环境时可显式使用 `-BuildOnly`，不能将其视为测试通过。
- `-Offline -PackageCache <本地NuGet缓存目录>` 可只读复用已经还原的依赖；`-OutputRoot <目录>` 可指定独立输出位置。
- `SkipLegacyBuildSteps=true` 只用于无硬件测试构建，跳过旧 XAML 合并工具和原生 DLL 复制；完整发布仍须包含架构匹配的 HDRController。
- CI 执行 x64 回归和 x86 编译。实际显示器、驱动、混合显卡及音频设备兼容性仍需实机验证。


### 原生构建与发布

`Build.ps1` 默认只显示计划，不覆盖既有发布包。实际操作需显式选择模式：

```powershell
.\Build.ps1 -NativeOnly -Platforms x64,x86 -PlatformToolset v145 -OutputRoot (Join-Path $env:TEMP 'AutoActions-native')
.\Build.ps1 -Publish -Platforms x64,x86 -PlatformToolset v145 -OutputRoot (Join-Path $env:TEMP 'AutoActions-release')
```

默认工具集仍为 v143；只安装 Visual Studio 2026 时可显式选择 v145，不会自动安装或修改全局工具链。发布流程先编译并核对原生 DLL，再执行自包含发布，检查本地化目录及运行时布局，最后生成 ZIP。用户配置、恢复备份和日志不会进入发布包。既有同名 ZIP 不会被覆盖，请更换输出目录或版本号。

验证翻译生成器可使用 `-CheckLocalization`（需要已有 Python 与 uv）；生成器及资源会复制到临时目录运行，不覆盖当前译文。CI 另有独立本地化检查任务。
