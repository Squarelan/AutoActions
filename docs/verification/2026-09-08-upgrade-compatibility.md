# 1.10.2 → 1.11.0 升级兼容性验证

> 历史快照：本报告检查的是精确清理名单修正前的空清单验证包。后续新包根目录 `UpdateData.json` 已补充 **14 项精确根文件清理名单**（13 个旧依赖及旧控制清单），见 [字体/托盘与清理兼容性记录](2026-09-08-font-tray-upgrade.md)。本页的残留推算不能外推到修正后的包；旧 Updater 端到端仍未执行。

> 本页保留当时的验证结论与限制。本地原始日志、截图、验证包及部署记录不随源码发布；下列证据名称不是仓库附件，本次文档整理未重新执行这些验证。

验证日期：2026-09-08。状态：**真实发布包与 IL 检查完成，独立回归 8/8 通过；旧 Updater 的端到端升级未执行，不冒充安装成功。**

## 1. 历史检查结论

| 环节 | 可证结论 | 证据及边界 |
|---|---|---|
| 自动发现 | **检查时不能自动发现这份本地 1.11.0。** 真实 1.10.2 二进制也查询 `Squarelan/AutoActions` 的 latest；当时公开 API 返回的 latest 是 `1.10.2`。 | 发布者须提供可被 latest 选中的正式 Release 和可识别的架构资产。本轮没有上传或更改 GitHub；该历史记录不是当前发布状态承诺。 |
| 下载／安装 | **发布包结构与旧更新器的逐文件覆盖协议相容，但本次不能承诺端到端安装已成功。** 新包有旧更新器所需的根目录 `UpdateData.json`，并包含主程序和自包含运行时。 | 旧更新器使用 `WebClient.DownloadFile`；当时两次真实运行申请均在审批阶段超时，未启动。未验证实际用户网络、GitHub 下载、文件锁、写入权限、真实主程序启动或操作系统兼容性。 |
| 配置迁移 | **标准旧格式的代表性 JSON 可由安全 1.11.0 读取、再保存并读回。** 更新文件清单不含用户配置；该历史快照的空清理名单不会删除它。 | 实际用安全 x64 发布包 DLL 跑过 3 项新增兼容测试及 5 项既有配置测试。只处理自建配置样本，未读取用户安装配置、实例化 `AutoActions.App` 或执行任何动作。不是用户全部历史配置／XML 的完整迁移验收。 |
| 残留 | **空清单快照不是干净升级。** 完整 1.10.2 原安装会保留 13 个旧专属文件，另保留旧 `UpdateData.json`，共 14 个确定的旧文件。`Update` 副本在旧 Updater 阶段保留，但新程序启动会尝试删除，不能计为最终必留。 | 精确名单、计数口径、真实旧 IL 和回归证据见下文。后续 14 项清理修正见页首链接；不能把“新更新器更安全”说成“第一次升级就已经使用新更新器”。 |

历史结论：发布之后具备直接覆盖升级的结构条件，但首次仍走旧升级器，没有新事务回滚保障，升级前必须独立备份；当时 GitHub 尚未提供这份 1.11.0 的自动发现入口。后续补齐清理清单并不等于旧升级器已经完成端到端实跑。

## 2. 检查的真实发布物

- 旧包：真实 1.10.2 正式 x64/x86 发布资产，逻辑名称为 `Release_AutoActions_1.10.2_x64.zip`、`Release_AutoActions_1.10.2_x86.zip`。
- 新包：当时空清单阶段的 1.11.0 x64/x86 本地验证包，不是后来加入清理名单和图形升级器的最终待发布包。
- 没有使用备份源码作为旧版本证据，也没有使用仓库 Releases 下可能过时的 1.11.0 包。
- 旧主程序集的 PE 元数据版本为 `AutoActions 1.10.2.0`；安全新包主程序集为 `AutoActions 1.11.0.0`。
- 原始包校验和与逐文件取证清单不随源码发布，不把历史本地包摘要冒充后来正式资产的校验值。

### 文件清单比较

只计文件，不计 Zip 目录项；路径保留子目录并按 Windows 不区分大小写的规则比较。

| 项目 | x64 | x86 |
|---|---:|---:|
| 1.10.2 文件数 | 42 | 42 |
| 安全 1.11.0 文件数 | 509 | 508 |
| 新旧共有路径 | 29 | 29 |
| 会被新载荷覆盖的共有文件（不含控制清单） | 28 | 28 |
| 新包新增路径 | 480 | 479 |
| 旧包有、新包无 | **13** | **13** |
| 13 个旧专属文件的总字节数 | **640792** | **641304** |

新包 x64 独有 `clrgcexp.dll`、`Microsoft.DiaSymReader.Native.amd64.dll`、`mscordaccore_amd64_amd64_10.0.1026.32716.dll`；x86 独有 `Microsoft.DiaSymReader.Native.x86.dll`、`mscordaccore_x86_x86_10.0.1026.32716.dll`。因此总数相差 1，而非丢了用户数据。

历史证据名称：四份逐文件路径／大小／SHA-256 清单 `package-inventory.json`，差集与计数 `package-diff.json`。当时用 `ConvertTo-Json` 输出，没有混用 FileInfo.Name 与 ZipEntry.FullName；原始文件不是仓库附件。

### 自包含运行时

该历史快照的两个架构 `AutoActions.runtimeconfig.json` 都声明 `tfm: net10.0`，`includedFrameworks` 包含 `Microsoft.NETCore.App 10.0.10` 和 `Microsoft.WindowsDesktop.App 10.0.10`；当时控制台 Updater 的 runtimeconfig 包含 `Microsoft.NETCore.App 10.0.10`。两包均实际包含 `coreclr.dll`、`hostfxr.dll`、`hostpolicy.dll`、`System.Private.CoreLib.dll`。后续 WPF 图形升级器的 Desktop Runtime 记录见 [升级器验证](2026-09-09-updater-ui.md)，不要把此快照当作最终 GUI 包说明。

因此它不是要求旧 Updater 自己变成 .NET 10 程序：旧 Updater 只负责复制新程序与运行时文件。自包含也不等于继承 .NET Framework 4.8 对全部旧 Windows 版本的支持；本次没有进行操作系统兼容性验收。

## 3. 第一次到底使用哪个 Updater

真实旧包内 `AutoActions.Updater.exe` 的程序集版本是 `1.0.0.0`；其 `.exe.config` 明确指定 `.NETFramework,Version=v4.8`。x64 与 x86 反汇编得到的 **356 条 IL 指令相同**，并非从当前源码猜测。

旧 `Globals.AutoUpdate` 的真实 IL 表明：

1. 以主程序目录建立 `Update` 子目录；若已有旧 `Update`，先删除这个目录。
2. `DirectoryCopy(..., true)` 复制原安装文件及子目录，跳过目标 `Update` 本身；用户配置也会随原安装被复制。
3. 启动复制出的旧 `AutoActions.Updater.exe`，传四个参数：下载标志、下载地址、原安装目录、当前进程名；随后通知原应用关闭。
4. 选择下载地址依据 **`Environment.Is64BitOperatingSystem`，不是当前进程架构**。所以 64 位 Windows 上的旧 x86 程序也会选择 x64 资产；本次没有把同架构清单比较冒充所有自动升级场景的动态验证。

旧 Updater 的实际执行语义：

- `Main` 用第 4 个参数作为 `callingProcess`；`Update` 的 `IL_0049: ldarg.2` 紧接 `Process.GetProcessesByName(string)`。**没有硬编码结束名为 AutoActions 的进程。**
- 旧逻辑按进程名及 `Process.StartInfo.WorkingDirectory` 筛选后可能调用 `Kill()`，不是新代码的 PID／映像路径核验，也不是可靠的退出等待协议。
- `GetZip` 把 URL 下载或本地文件复制到其私有临时目录；`Update` 解压新 Zip，读取新载荷的 `UpdateData.json`。
- 从载荷文件列表里移除 `UpdateData.json`，其余文件按相对路径安装：先删除同名目标，再移动新文件。**没有整目录镜像同步，也没有事务回滚。** 卫星资源子目录会被保留，不会全部压平到根目录。
- 最后只遍历 `FilesToDelete`。旧版对每个删除项先调用 `Path.GetFileName`，所以子目录清理语义与新版不同。
- `Main` 成功后启动 `<目标目录>/<第四参数>.exe`；异常路径包含 `Console.ReadKey()`。本次没有对旧安装或异常提示注入用户输入。
- `finally` 只删除 `GetTempPath()/GetRandomFileName()` 创建的解压工作目录，**不会删除启动旧 Updater 的安装内 `Update` 副本**。

**不能停在旧 Updater 的 finally 就推断最终残留。** 指定安全 1.11.0 包的 x64、x86 `App.Main` 均调用 `CleanupUpdateFolder()`；方法中的 15 条 IL 相同：构造安装目录下的 `Update` 路径，存在时 `Directory.Delete(updatePath, true)`，捕获并忽略失败。x64 `Main IL_008d` 即调用点。删除成功后副本消失；若旧 Updater 文件仍被占用、权限不足或启动未到达此步骤，可能保留全部或部分副本；下一次正常启动会再次尝试。这是新主程序的启动行为，不是旧更新器突然具备了新事务保障。本次只读 IL，没有调用该方法或构造 App。

历史 IL 证据名称：`new-startup-cleanup.il`、`new-main.il`、`new-x86-startup-cleanup.il`、`new-x86-main.il` 与摘要 `startup-cleanup-evidence.json`；旧版相关记录包括 `updater.il`、`autoupdate.il`、`github.il`、x64 的 `directory-copy.il` 和 `save-settings.il`。它们仅是本地证据标识。关键偏移：`Main IL_0046–004c` 为第四参数传递，`Update IL_0049–0076` 为进程筛选／Kill，`IL_0085–009f` 排除控制清单，`IL_0127–013b` 为先删后移，`IL_018c–0194` 为删除项取 basename，`Main IL_00a5–00ab` 为临时目录清理。

## 4. 空清单快照的精确残留名单与计数口径

以下计数仅对应改动前的空清单包。文件均为**原安装根目录中的旧专属程序／兼容文件**，不是用户数据；两架构名单相同：

| 旧文件（安装根目录相对名） | x64 字节 | x86 字节 |
|---|---:|---:|
| `AutoActions.Core.dll` | 3584 | 4096 |
| `AutoActions.Updater.exe.config` | 184 | 184 |
| `CodectoryCore.dll` | 26112 | 26112 |
| `CodectoryCore.Logging.dll` | 13312 | 13312 |
| `CodectoryCore.Windows.dll` | 32768 | 32768 |
| `CodectoryCore.Windows.FileSystem.dll` | 14848 | 14848 |
| `GithubSharp.Core.dll` | 78848 | 78848 |
| `GithubSharp.Plugins.CacheProviders.ApplicationCacher.dll` | 6656 | 6656 |
| `GithubSharp.Plugins.CacheProviders.WebCache.dll` | 5632 | 5632 |
| `GithubSharp.Plugins.LogProviders.SimpleLogProvider.dll` | 5632 | 5632 |
| `Microsoft.Management.Infrastructure.dll` | 36864 | 36864 |
| `System.Management.Automation.dll` | 360448 | 360448 |
| `System.Windows.Interactivity.dll` | 55904 | 55904 |

除此之外：

- **旧 `UpdateData.json` 在该快照中也保留原字节。** 新清单只作为控制输入、不参与安装；该快照的空删除名单没有删除原安装里的旧清单。旧清单带 `$type`，新清单是无 `$type` 的普通 JSON；泛型 `DeserializeObject<UpdateData>` 并不要求必须存在 `$type`。
- 如果用旧 `Globals.AutoUpdate` 走完整入口，`Update` 副本含原安装中的全部 42 个发布包文件，另加当时的用户数据和自定义文件。旧更新器自身不会删除它，但新 1.11.0 启动时另有尽力清理；副本不是必然永久残留。
- 对“完整、干净解压的 1.10.2，没有额外文件，升级成功”这一明确基线：**旧 Updater 完成、尚未执行新 App 启动清理时**，13 个旧专属文件 + 1 个旧清单 + Update 中 42 个旧发布文件 = **56 个旧文件副本**；**新 App 启动清理成功后**，确定保留的旧文件变为 **14 个（13 + 1）**。清理失败可能留下 42 个副本中的全部或部分，数量不可在未运行真实 App 时硬报为固定 42。13、14、56 是不同阶段／分类口径，不能混用。
- 同一基线下，排除用户数据、运行时生成文件和 `Update` 后，安装文件数为 x64 **522**／x86 **521**。新 App 启动清理之前计入完整 42 文件副本时为 **564／563**；启动清理成功后回到 **522／521**。这些是**真实清单与 IL 推出的分阶段计数，不是旧 CLI 或真实 App 实跑测量值**。
- 用户已有文件、以前手动清理、复制失败或升级中途失败会改变实际数量。本次没有读取正在运行的用户安装，不能冒称已经数过它。

## 5. 应保留的数据与配置兼容边界

应保留 `UserSettings.json`、仍在使用的 `UserSettings.xml`、`Backup_Settings_*.json`、诊断日志 `AutoActions.log`、用户自建配置／脚本／子目录，以及配置引用的安装目录外文件。不能为了“零残留”删空安装目录或广泛删除 DLL／JSON。`Update` 是程序保留的临时副本目录，1.11.0 启动会清理它；其中的副本不是应长期保留的唯一用户数据，用户不应把唯一配置／脚本存放在那里。

当前读取流程位于 `Source/AutoActions/Globals.cs` 与 `Source/AutoActions/UserAppSettings.cs`：先读 JSON，否则兼容 XML；加载后保存 JSON。无效 JSON／不受允许的 `$type` 可能进入备份旧 JSON、建立默认配置的错误处理路径，因此不能承诺所有损坏或扩展格式都无感迁移。

代表性旧配置样本依据真实 1.10.2 PE 类型名及 `SaveSettings` 的 `TypeNameHandling.Objects / Simple` 组装；验证了语言、自动更新／全局动作开关、Profile GUID、`RunProgramAction` 类型、参数、含 `AutoHDR` 的用户路径，以及再保存后读回。**只反序列化动作描述，从不调用 RunAction。** 用户真实配置、全部六类动作的历史变体与 XML 实际样本不在本次验收范围内。

## 6. 当前新 Updater 的清理语义和安全特性

`Source/AutoActions.Updater/UpdateTransaction.cs` 构造操作集合时仅加入：

1. 新载荷中的文件（排除载荷 `UpdateData.json`）；
2. `FilesToDelete` 明确列出的相对路径。

它不会扫描安装目录寻找“新包没有的文件”后自动删除。因此，**即使直接使用新 Updater，空名单也不是清理旧依赖的办法**。Updater 事务成功后只清自己的工作区，回滚失败时保留恢复材料；这不能覆盖新主程序随后调用 `App.CleanupUpdateFolder` 的另一条清理路径。

新实现增加的清单类型限制、显式路径／重解析点检查、PID 或可执行文件路径核验、等待退出、备份回滚和非交互错误码，来自 `Source/AutoActions.Updater/Program.cs`、`UpdateData.cs`、`UpdatePaths.cs`、`UpdateTransaction.cs`。**首次从旧版发起升级不会自动获得这些实现**；只有旧过程把新 Updater 安装好后，未来更新才会使用它。没有据此宣称旧版必定存在某个未经测试的 Zip traversal 漏洞。

## 7. 当时提出的清理建议（后续已落实 14 项）

1. 在 `Source/AutoActions/UpdateData.json` 的 `FilesToDelete` 中加入上述 13 个精确根目录旧文件名，再重新打包两个架构；安全新包 `AutoActions.deps.json` 不声明这些旧库。
2. 另明确加入旧控制清单 `UpdateData.json`，合计 14 项。当时检查的空清单包未含此修复；后续字体/托盘新包已落实，不能把历史残留推算冒充当前包结果。
3. **不要向旧版兼容清单加入目录、通配符或带子目录的清理项。** 旧版取 basename；新版又要求目标是文件。安装内 `Update` 默认应复用已经存在的 `Source/AutoActions/App.xaml.cs` → `CleanupUpdateFolder`，不要另建重复清理机制；若实际发现锁文件残留，再在旧 Updater 退出后由用户确认处理，不能让仍在运行的旧 Updater 删自身目录。
4. 保留用户配置及其备份。首次升级没有新事务保障，升级前应做独立备份；需要最少旧文件的部署可由用户确认后使用干净新目录迁移配置，而不是让本调查擅自操作原安装。

## 8. 独立回归验证

当时本项调查新增的测试源为 `tests/AutoActions.RegressionTests/UpgradeCompatibilityTests.cs`。复用已有 `UpdaterTests.Fixture`、`UpdaterTests.Apply`、`TestDirectory`、`Check` 和自动发现测试入口；没有修改这些共享文件，没有新增 NuGet 包或测试框架。

当时为避免并发构建和项目自定义输出路径污染，临时 harness **直接引用指定安全 x64 发布包 DLL**，只编译已有 runner／fixture、既有 SettingsTests 和本次独立测试；不重建或启动生产 App。该临时 harness 不包含在源码仓库中。

```text
PASS UpgradeCompatibility.EmptyManifestPreservesLegacyFilesAndUserData
PASS UpgradeCompatibility.ExplicitCleanupPreservesUserData
PASS UpgradeCompatibility.Reads1102TypedSettingsWithoutRunningActions
Results: 3 passed, 0 failed, 3 total.

PASS Settings.round_trip_preserves_action_types_and_user_paths
PASS Settings.atomic_replace_allows_existing_readers
PASS Settings.failed_save_preserves_previous_file
PASS Settings.rejects_unapproved_polymorphic_types
PASS Settings.rejects_null_document
Results: 5 passed, 0 failed, 5 total.
```

测试证明 **Updater 事务层**的空名单保留旧文件／旧清单／Update 副本及用户数据，精确 13 项清理只删指定根文件，代表性旧配置兼容。测试不运行 `App.Main`，因此“事务层保留 Update”不能推出“正常新程序启动后 Update 必留”；后者已由两架构发布 IL 另行核实。它们是清理契约和配置兼容回归，不是假装端到端旧进程升级测试，也不表示本次修复了生产代码。回归临时目录内剩余文件数为 0。

历史日志名称：`regression-build.log`、`regression-UpgradeCompatibility.log`、`regression-Settings.log`，原始日志不随源码发布。

## 9. 已执行方法与未执行边界

### 实际运行（限定发布包输入与自有临时目录）

以下是当时已执行方法的通用说明，不是仓库内随附的临时脚本或完整复现环境：

- PowerShell `.NET ZipFile.OpenRead` 与 `ConvertTo-Json`：读取四个真实 ZIP 的文件清单、runtimeconfig、UpdateData；以 `Get-FileHash -Algorithm SHA256` 及逐条目 SHA-256 保存取证清单。
- `System.Reflection.Metadata.PEReader`：读取旧主程序、旧 Updater、旧 Core 及安全新主程序集元数据，没有加载／执行旧主程序。
- 已安装的 .NET Framework `ildasm.exe`：对旧 x64/x86 Updater 输出 IL，并分别检查旧 `AutoUpdate`、`GetGitHubData`、x64 `DirectoryCopy` 与 `SaveSettings`。复核时由验证者指定自己的工具位置、已解压发布包与输出目录，不依赖原机器路径。
- 对安全 1.11.0 的 x64/x86 `AutoActions.dll` 检查 `App.Main`、`App.CleanupUpdateFolder`，确认启动清理调用及两架构相同的 15 条方法 IL；没有执行 Main。
- .NET Framework `csc.exe /nologo /target:winexe /platform:anycpu` 只编译自建 marker／回环服务器 fixture；该 fixture **没有启动**。
- `dotnet msbuild` 只评估 OutputPath、IntermediateOutputPath、MSBuildProjectExtensionsPath、SkipLegacyBuildSteps，发现生产项目显式输出路径会覆盖 artifacts 设置，因此**没有执行生产项目构建**。
- 临时 harness 使用 Release 配置和空离线源构建。最终 0 警告、0 错误；第一次采用含 Windows SDK 版本的 TFM 时出现 `NU1101 Microsoft.Windows.SDK.NET.Ref`，改用本测试足够的 `net10.0-windows` 后依赖已安装框架完成，**没有下载依赖**。
- 使用 `ProcessStartInfo` 启动独立命名的回归 apphost，分别过滤 `UpgradeCompatibility.` 和 `Settings.`；设置 `UseShellExecute=false`、隐藏窗口、重定向输出及隔离 TEMP/TMP。启动的是回归入口，不是生产主程序；结果见上节 3/3 与 5/5。
- 只读查询 [GitHub latest API](https://api.github.com/repos/Squarelan/AutoActions/releases/latest)，当时返回 [1.10.2 Release](https://github.com/Squarelan/AutoActions/releases/tag/1.10.2)。

### 未执行：旧 Updater 真实升级

通过 IL 安全检查后，真实旧 Updater 的隔离升级申请两次均在审批阶段超时，**没有创建升级进程**。未在超时后换通道启动旧 Updater，也没有注入交互输入。

原计划使用重命名的旧 Updater、自建无害重启 marker、仅监听回环地址的单次下载服务和自有 TEMP/TMP，检查逐文件哈希及残留，覆盖 x64→x64、x86→x86、x86→x64。**这些只是准备好的步骤，没有端到端结果。** 预期的 `matrix` 结果目录没有产生，不能用作成功证据。临时运行脚本与 fixture 不随源码发布。

无害重启 fixture 不会执行真实 `App.Main` 的启动清理；即使未来单独跑通，也只能证明旧 Updater 阶段，不能代替正常新 App 启动后的最终残留验证。后续新图形升级器的隔离实跑见 [2026-09-09 记录](2026-09-09-updater-ui.md)，不能追溯算作旧 1.10.2 升级器已验收。

## 10. 历史修改范围与复现边界

当时本项调查仅新增／维护 `tests/AutoActions.RegressionTests/UpgradeCompatibilityTests.cs` 与本页文档。原始解压副本、IL、取证清单、临时升级脚本、harness 和日志为本地验证产物，不随源码发布。仓库内可运行的统一隔离回归入口见 [简体中文 README](../../README.zh-CN.md)，不能把临时 harness 名称当作已提交的工具。

当时没有还原他人的改动，没有修改生产代码、项目文件或 NuGet 配置，没有访问或修改实际用户安装配置、结束用户进程，也未运行真实主程序、HDR／分辨率／音频动作或上传发布。仅本地测试数据由既有夹具清理，已启动测试进程均正常退出。