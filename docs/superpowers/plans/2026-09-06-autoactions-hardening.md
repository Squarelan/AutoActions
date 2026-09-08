# AutoActions 稳定性加固实施计划

> 历史计划（2026-09-06）：以下清单记录当时的拟实施步骤，不是已完成验证证明；部分拟建检查后来由回归项目承接。当前可运行入口见仓库根 README.zh-CN.md 与 scripts/run_verification.ps1，测试结果与限制见 docs/verification。文件清单中的路径均相对于仓库根目录。

**Goal:** 修复 AutoActions 在 .NET 10 下的动作执行、更新、构建发布、配置验证和数据持久化问题。

**Architecture:** 保持现有 WPF/MVVM 和 ProfileAction 模型，仅在共享回调、更新器参数、构建入口、配置图校验和文件写入边界增加安全实现。硬件相关逻辑只做静态/隔离验证，不在测试中调用真实 HDR 或音频 API。

**Tech Stack:** C# / WPF / .NET 10 / PowerShell / MSBuild / Newtonsoft.Json / 原生 C++ HDRController。

**Spec:** [稳定性加固规格](../specs/2026-09-06-autoactions-hardening.md)

## Global Constraints

- 继续使用 `net10.0-windows10.0.19041.0`。
- 不启动主程序，不修改真实 HDR、音频设备或用户进程。
- 不增加第三方依赖。
- 兼容现有 JSON/XML 配置和 x64/x86 发布。
- 所有非平凡逻辑留下可运行回归检查。

---

### Task 1: 动作日志回调和 Profile 图校验

**Files:**
- Modify: `Source\AutoActions\Profiles\Actions\ProfileActionBase.cs`
- Modify: `Source\AutoActions.Displays\DisplayManagerBase.cs`
- Modify: `Source\AutoActions\Profiles\Actions\ReferenceProfileAction.cs`
- Modify: `Source\AutoActions\Profiles\Profile.cs`
- Modify: `Source\AutoActions\Profiles\Actions\DisplayAction.cs`
- Modify: `Source\AutoActions\Profiles\Actions\AudioDeviceAction.cs`
- Modify: `Source\AutoActions\Profiles\Actions\RunProgramAction.cs`
- Modify: `Source\AutoActions\Profiles\Actions\CloseProgramAction.cs`
- Create: `scripts\verify_action_safety.ps1`

**Interfaces:**
- `ProfileActionBase.CallNewLog(LogEntry)` 保持 protected 调用方式，但使用现代 .NET 安全异步调用。
- `ReferenceProfileAction.IsLoopFree()` 对无效引用和环返回 false。
- 现有动作公开属性和 JSON 键保持不变。

- [ ] 编写隔离失败检查：当前 `Delegate.BeginInvoke` 必须能复现 `PlatformNotSupportedException`；当前环配置检查必须不能让验证进程崩溃。
- [ ] 运行失败检查并记录实际错误。
- [ ] 替换日志回调并保证单个日志订阅者异常被隔离。
- [ ] 使用 profile GUID DFS + recursion stack 重写循环检测。
- [ ] 修正动作空值保存条件、进程释放、大小写无关的进程名处理和 `Display.Equals/GetHashCode`。
- [ ] 运行 `scripts\verify_action_safety.ps1`，确认回调、坏引用和动作校验通过。

### Task 2: 自动更新器可靠性

**Files:**
- Modify: `Source\AutoActions\Globals.cs`
- Modify: `Source\AutoActions.Updater\Program.cs`
- Modify: `Source\AutoActions.Updater\UpdateData.cs`
- Create: `scripts\verify_updater_args.ps1`

**Interfaces:**
- 更新器继续接受旧的 4 个参数，并额外接受可选 PID。
- 主程序传入当前进程 PID；更新器按 PID 等待/终止旧进程。

- [ ] 编写失败检查：读取 `GetProcessesByName` 返回对象的 `StartInfo.WorkingDirectory` 必须复现 `InvalidOperationException`。
- [ ] 运行失败检查并记录错误。
- [ ] 改用 PID、等待退出和超时处理；失败时返回非零退出码而不是 `ReadKey()` 阻塞。
- [ ] 确认临时目录在成功/失败路径都能清理。
- [ ] 运行隔离更新器参数检查，不下载、不覆盖真实安装目录。

### Task 3: 原生 HDR 构建和发布目录

**Files:**
- Modify: `Build.ps1`
- Modify: `Source\AutoActions\AutoActions.csproj`
- Modify: `.gitignore`
- Modify: `Source\HDRController\HDRController\HDRController.vcxproj`
- Create: `scripts\verify_release_layout.ps1`

**Interfaces:**
- `Build.ps1` 继续生成 `Releases\Release_AutoActions_<version>_<platform>.zip`。
- 主项目继续从明确的 x64/x86 native 输出复制 `HDRController.dll`。

- [ ] 编写发布布局失败检查：在 native DLL 缺失时必须明确失败。
- [ ] 将 C++ Release 构建纳入 x64/x86 发布步骤或明确验证其输入。
- [ ] 在每个 publish 开始前清理目标目录，避免陈旧文件进入 ZIP。
- [ ] 保留本地化卫星程序集目录。
- [ ] 运行 release layout 检查，确认 native DLL、zh-Hans、zh-Hant 和 de 目录均存在。

### Task 4: 配置持久化和本地化生成器

**Files:**
- Modify: `Source\AutoActions\UserAppSettings.cs`
- Modify: `Source\AutoActions\Globals.cs`
- Modify: `gen_zh.py`
- Modify: `gen_zh_hant.py`
- Create: `scripts\verify_localization.ps1`

**Interfaces:**
- `UserAppSettings.SaveSettings(UserAppSettings, string)` 签名保持不变。
- JSON/XML 读取路径和升级键名保持兼容。

- [ ] 编写失败检查：模拟写入中断时原文件不能被截断；生成器输出必须包含当前资源中的全部键。
- [ ] 实现临时文件写入和原子替换，保留旧文件作为 fallback。
- [ ] 对 `TypeNameHandling` 增加允许的动作/配置类型白名单。
- [ ] 同步简体/繁体翻译字典中的 Language、LanguageAuto、RestartRequired、DisplayName。
- [ ] 运行资源键和翻译漂移检查。

### Task 5: 构建、静态诊断和完整回归

**Files:**
- Modify: `Source\AutoActions.sln`
- Create: `scripts\run_verification.ps1`

- [ ] 运行 action safety、updater args、release layout、localization 检查。
- [ ] 运行 x64/x86 Debug 和 Release 构建。
- [ ] 运行 x64/x86 self-contained publish 到临时目录。
- [ ] 检查发布目录中不包含 `UpdateData.json` 以外的临时/测试文件，且卫星程序集目录未被扁平化。
- [ ] 运行 `git diff --check`、`git status --short` 和最终诊断。
- [ ] 报告仍然无法在无硬件环境验证的内容。
