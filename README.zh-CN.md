# AutoActions — 简体中文文档

[English](README.md) | **简体中文** | [繁體中文](README.zh-TW.md)

AutoActions 根据应用程序的启动、关闭和焦点变化，自动执行显示器、音频设备及程序动作。

> 本仓库是 [Codectory/AutoActions](https://github.com/Codectory/AutoActions) 的中文化分支，由 Squarelan 维护。2026-07-21 新增简体中文（zh-Hans）和繁体中文（zh-Hant）界面资源；2026-09-09 的 1.11.1 更新托盘、窗口记忆与稳定性；2026-09-10 的 1.11.2 增加升级器四语、原生圆角、标题栏修复与图标/启动图改进；2026-12-26 的 1.11.3 修复同名进程误触发、原生 HDR/显示/音频及 x86 `SHFILEINFO` 互操作问题，加固升级器并将 `Newtonsoft.Json` 升至 `13.0.4`；同日 1.11.4 紧急修复 `1.11.3` 中 `GlobalAutoActions` 只读绑定导致设置页开关与下拉框为空的问题。原始版权 © Heiko Thome / Codectory，继续遵循 **GNU GPL v3**；许可证正文不翻译。

## 下载与快速开始

当前版本：**1.11.4**（[发布页](https://github.com/Squarelan/AutoActions/releases/tag/1.11.4)）。

| 系统 | 下载 |
| --- | --- |
| 64 位 Windows（推荐） | [Release_AutoActions_1.11.4_x64.zip](https://github.com/Squarelan/AutoActions/releases/download/1.11.4/Release_AutoActions_1.11.4_x64.zip) |
| 32 位 Windows | [Release_AutoActions_1.11.4_x86.zip](https://github.com/Squarelan/AutoActions/releases/download/1.11.4/Release_AutoActions_1.11.4_x86.zip) |

- 面向 **Windows 10 / 11**；压缩包自带 **.NET 10 Windows Desktop Runtime**，无需额外安装 .NET。
- 解压到有写入权限的目录，运行 `AutoActions.exe`，然后建立配置、添加应用并分配配置。
- 程序配置保存在安装目录的 `UserSettings.json`。手动替换程序前先退出旧版本，并备份整个安装目录。
- 发布页提供 `SHA256SUMS.txt`，可使用 `Get-FileHash <压缩包路径> -Algorithm SHA256` 核验下载文件。

### 从旧版本升级

1.11.0 / 1.11.1 / 1.11.2 / 1.11.3 可通过程序内检查更新获取本版。**从 1.10.2 首次升级请先完整备份**：第一次仍由旧版本自带的升级器执行，不会中途变成新版图形界面，也没有新版事务回滚保障。

新包中的 `UpdateData.json` 包含 14 项精确旧文件清理名单，不是按“新包中不存在”删除所有未知文件；配置、日志、备份与自定义文件保留。旧升级器完整端到端尚未实跑，不能保证所有机器和网络环境都无差异，详见[升级兼容性说明](docs/verification/2026-09-08-upgrade-compatibility.md)。

## 1.11.4 的主要改进

**2026-12-26 紧急修复**解决 **1.11.3** 引入的 WPF `DataBindEngine` 绑定回归：

- **恢复设置页开关与下拉框显示**：`1.11.3` 误将 `DisplayManagerBase.GlobalAutoActions` 改为只读属性，而 `MonitorManagerView.xaml` 的 `ToggleSwitch.IsChecked` 默认使用 `TwoWay` 绑定，触发异常中断了后续绑定队列，导致设置页显示为空（用户的 `UserSettings.json` 并未丢失）。本版恢复 `GlobalAutoActions` setter 转发至 `SelectedHDR`，将 `MonitorManagerView.xaml` 与 `StatusView.xaml` 的只读开关改为 `Mode=OneWay`，并新增 `AuditFix.MonitorManagerAndSettingsBindingsSucceed`。

本版验证结果见[1.11.4 发布验证记录](docs/verification/2026-12-26-release-1.11.4.md)。

## 1.11.3 的主要改进

**2026-12-26 维护与安全修订**在 **1.11.2** 基础上集中修复进程匹配、底层互操作、升级器安全与稳定性问题：

- **精确可执行路径匹配**：按需通过 `QueryFullProcessImageName` 查询受监控进程的完整路径，解决不同目录下同名 `.exe` 互相误触发配置的问题；当进程路径不可读（如反作弊/PPL）或配置为 `.lnk` 时平滑回退到进程名匹配。同时修复 `ApplicationFrameHost` 前台 UWP 窗口识别。
- **原生 HDR、显示、音频与图标互操作修复**：重写 `HDRController.dll`（修正 Windows 11 24H2 构建号 `26100`、`UseNewApi()` 调用、`QueryActiveDisplayConfig` 真实长度与目标筛选、`_GetColorDepth` 与内存泄漏）；恢复 `DEVMODEA` 156 字节顺序布局、Optimus/非 NVIDIA 容错与线程安全 `DisplayManager`；修复 CoreAudio `IMMEndpoint` `[PreserveSig]`、`Blob`/`PropVariant` 布局、COM 释放、AB-BA 死锁与音量回调重入；将 `IconHelper.SHFILEINFO` 修正为 `CharSet.Unicode` 以匹配 `SHGetFileInfoW`，消除读取图标时约 340 字节的栈缓冲区溢出及 x86 `AccessViolationException` 崩溃。
- **升级器安全加固与依赖升级**：在初始请求及每次手动重定向时强制 HTTPS 与可信 GitHub 域名白名单（`github.com` / `*.githubusercontent.com`），增加空闲超时、下载与解压体积/条目上限、`QueryFullProcessImageName` PID 校验、只读属性清理与受限目录重解析点检查。`Newtonsoft.Json` 从 `13.0.1` 升级至 `13.0.4`（修复 CVE-2024-21907，当前 0 已知漏洞）。
- **生命周期、界面与回归测试**：修复 `FixAssignments` 死循环、后台服务/设置生命周期、托盘跨线程封送与资源释放、`ApplicationItem` GDI+ 文件锁泄漏、XAML/主题一致性、构建脚本与本地化细节，清理多余的已跟踪临时文件，并新增 **18 项回归测试**（`Process.*` 与 `AuditFix.*`，总计 **328 项**）。

本版具体结果与限制见[1.11.3 发布验证记录](docs/verification/2026-12-26-release-1.11.3.md)。**界面布局较 1.11.2 未变**，下方仍展示 1.11.2 演示截图；Windows 10、物理 HDR 硬件、跨显示器 DPI 切换及 `1.10.2` 完整端到端升级未在本轮实机认证。

## 1.11.2 的主要改进

**2026-09-10 修订**在 **1.11.0 已有的 Fluent 界面与图形升级器**、**1.11.1 的托盘与窗口稳定性改进**基础上继续完善：

- **升级器四语言支持**：**46 条界面文案**支持英文、德文、简体中文和繁体中文；由主程序启动时，通过子进程环境跟随主程序的 `CurrentUICulture`，独立启动则沿用系统文化。技术异常详情保留原文，**旧 4/5 参数升级协议不变**。
- **Windows 11 原生圆角**：主窗口、标准对话框与升级器请求 `DWMWCP_ROUND`；圆角半径以及最大化、Snap 贴边时的直角行为均由系统决定。
- **修复标题栏按钮重复**：由 `WindowChrome` 独占 DWM 玻璃边距，Mica 辅助器不再覆盖，包含信息、日志等实际 `DialogService.ShowDialog` 模态路径。
- **圆角透明多尺寸图标**：ICO 包含 **16/20/24/32/40/48/64/96/128/256 px 共 10 档尺寸**，外角透明；64 px 及以下使用简洁波形，96 px 及以上保留完整字标。
- **启动与升级提示图像圆角**：原图采用 **16 DIP 圆角**、外角透明，**不改变显示时长**。

本版具体结果与限制见[1.11.2 发布验证记录](docs/verification/2026-09-10-release-1.11.2.md)。**Windows 10 与物理显示器的 DPI 切换尚未全面认证。**

## 1.11.1 的主要改进

- **托盘菜单更紧凑**：一级菜单默认约 132 DIP；二级菜单稳定对齐，在屏幕边缘自动换向，长中文名称省略显示并提供完整提示。
- **窗口大小和位置记忆**：保存正常窗口边界与最大化状态，显示器移除后恢复到可见区域；保存失败保留待保存状态，之后隐藏或关闭时重试。
- **更自然的交互反馈**：保留原生窗口动画支持，标题栏按钮增加短暂悬停、按压及释放反馈，遵循系统动画设置。
- **保持原有行为**：关闭到托盘、重新打开窗口、即时输入校验及图形升级器的忙碌关闭保护继续有效。

界面基于 **WPF + .NET 10 + WPF-UI 4.3.0**，采用 WinUI / Fluent 风格，并非原生 WinUI 3 迁移。使用 Segoe UI Variable 系列字体及系统中文字体回退，不额外打包微软字体。

## 功能

### 配置与应用事件

可把同一配置分配给多个应用；配置支持 **已启动、已关闭、获得焦点、失去焦点** 四类事件，并可创建状态页和托盘中的快捷动作。

### 动作类型

- **显示器**：切换 HDR、分辨率、刷新率和色深，并选择要管理的显示器。
- **音频**：切换默认播放或录音设备。
- **运行/关闭程序**：启动程序或脚本，等待退出，或关闭指定进程。
- **引用配置**：复用已有配置的动作，检查循环引用。

### 其他能力

支持当前用户登录后自启。部分游戏需要在启动前启用 HDR，可按需开启兼容性重启模式；该模式会关闭并重启对应程序，使用前请注意未保存的数据。

## 最新界面截图

以下为 **1.11.2 真实 WPF 界面的演示状态**，界面语言为简体中文，未使用私人配置。菜单图由两个真实弹出窗口按实际位置组合；组合图与 `RenderTargetBitmap`（RTB）图仅展示 WPF 布局和状态，不认证原生 DWM 圆角、Mica 合成或系统动画轨迹。可在设置中切换界面语言。

### 浅色主窗口
![AutoActions 1.11.2 浅色主窗口](Screenshots/1.11.2/main-light.png)

### 深色主窗口
![AutoActions 1.11.2 深色主窗口](Screenshots/1.11.2/main-dark.png)

### 紧凑托盘与对齐的二级菜单
![AutoActions 1.11.2 紧凑托盘菜单](Screenshots/1.11.2/tray-light.png)

### 显示器动作编辑
![AutoActions 1.11.2 显示器动作编辑](Screenshots/1.11.2/display-action.png)

### 图形升级器入口
![AutoActions 1.11.2 图形升级器](Screenshots/1.11.2/updater.png)

## 语言支持

支持自动跟随系统，以及手动选择 **English、Deutsch、简体中文、繁體中文**。在设置中修改语言后，重启程序生效。

## 开发、验证与打包

需要 **PowerShell 7、.NET 10 SDK**；生成原生 HDR 组件还需要 Visual Studio 的 Desktop development with C++ 工具链。构建脚本默认选择 `v143`，可通过 `-PlatformToolset` 指定本机已安装的其他版本，例如 `v145`。

在仓库根目录的 PowerShell 中运行：

```powershell
# x64 隔离构建与回归测试
.\scripts\run_verification.ps1 -Platforms x64 -Configurations Release

# 只查看构建计划，不写入发布目录
.\Build.ps1

# 生成新的自包含 x64/x86 压缩包，不覆盖已有同名产物
.\Build.ps1 -Publish -Platforms x64,x86 -OutputRoot .\Releases\1.11.4
```

执行 x86 回归需要 x86 .NET 10 Desktop Runtime；只检查编译可加 `-BuildOnly`。交互式桌面验证中可能触发既有的 `Fluent.ActionEditor` 前台窗口句柄断言，构建成功不代表回归测试全部通过；本版具体结果与限制见[1.11.4 发布验证记录](docs/verification/2026-12-26-release-1.11.4.md)。测试使用隔离窗口与替身设备，不应执行真实用户动作。

## 许可证

本项目采用 [GNU 通用公共许可证 v3.0](LICENSE)。保留上游版权与修改说明；依赖及引入组件遵循各自许可证。
