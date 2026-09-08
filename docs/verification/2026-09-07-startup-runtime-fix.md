# 启动失败：WindowsBase 运行时覆盖

> 本页保留当时的验证结论与限制。本地原始日志、截图、验证包及部署记录不随源码发布；下列证据名称不是仓库附件，本次文档整理未重新执行这些验证。

## 已确认根因

Windows Application/.NET Runtime 事件日志记录 AutoActions 启动时抛出 FileNotFoundException，要求 WindowsBase 10.0.0.0。同步目录中虽然存在 WindowsBase.dll，但它是16168字节的4.0.0.0占位程序集；SHA256与Microsoft.NETCore.App.Runtime中的文件相同。WPF需要的是Microsoft.WindowsDesktop.App.Runtime的10.0.0.0实现（2176808字节）。

Build.ps1原来无差别合并Updater发布目录，覆盖了主WPF程序的共享运行时文件。此前的布局检查只查存在和架构，未查这个托管程序集版本，因而漏报。

## 修复

- 合并Updater时只覆盖Updater自己的文件；共享依赖保留主程序版本，缺失的依赖才补充。
- 新增真实文件合并回归，已先复现覆盖错误，再验证通过。
- 发布布局检查新增WindowsBase名称/10.0.0.0版本验证；旧错误ZIP现在会被拒绝。
- 本地部署中的安装位置、配置摘要和恢复副本不列入公开文档；本地验证产物不随源码发布。

## 实际启动对照

在独立临时目录使用空应用分配、禁用更新/自启、隐藏启动窗口的配置：

1. 原错误包启动退出码-532462766，stderr明确为WindowsBase 10.0.0.0加载失败。
2. 仅替换WindowsBase为WPF版本后，进程持续运行12秒，日志出现Initialized、Process watcher started、Threads started。

该验证真正执行了应用启动，不只检查文件存在；没有启用任何自动动作，没有改动用户配置或切换显示模式。

## 更新交付

- x64/x86新包均通过增加WindowsBase程序集版本校验后的目录与ZIP检查。
- 修正后的 x64/x86 包属于当时的本地验证产物，不在本页提供下载，也不能当作已发布的 GitHub 资产。
- 使用现有配置的隔离副本（禁用应用分配、快捷动作与自动更新）也完成了初始化；配置副本及其摘要不公开。
- WindowsBase 修复前的历史验证包存在此运行时冲突，不应继续使用。
