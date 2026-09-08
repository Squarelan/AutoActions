# AutoActions 稳定性加固规格

**日期：** 2026-09-06

## 目标

在不改变 AutoActions 现有 WPF 界面和配置模型的前提下，修复 .NET 10 运行时动作失败、自动更新失败、原生 HDR 构建不可复现、配置引用循环崩溃、动作空引用、资源泄漏、配置写入损坏和本地化脚本漂移问题。

## 约束

- 目标框架继续使用 `net10.0-windows10.0.19041.0`。
- 不启动主程序，不主动修改真实 HDR、音频设备或用户进程。
- 不引入新的第三方依赖，测试优先使用现有 SDK/PowerShell/C# 能力。
- 保留现有 UserSettings.json 和旧 UserSettings.xml 兼容读取。
- 保留 x64/x86 发布产物和现有 GitHub fork 更新源。
- 生产代码中的异常不得通过 `throw ex` 丢失原始堆栈。

## 设计

1. 用 `ThreadPool.QueueUserWorkItem`/安全调用替换现代 .NET 不支持的委托 `BeginInvoke`，动作回调异常不得阻断动作。
2. 更新器接收主程序 PID，等待旧进程退出后覆盖文件；旧参数保持向后兼容。
3. `Build.ps1` 先构建 `HDRController.sln`，验证 native DLL 存在，再发布托管应用；清理共享目录避免陈旧文件。
4. 用基于 GUID 的 DFS 检测 Profile 引用环，所有无效引用返回 false 而不是递归崩溃。
5. 统一动作保存条件和执行前空值检查，补齐 Process/Bitmap 等资源释放。
6. 用临时文件 + `File.Replace`/fallback move 原子保存配置。
7. 将中文翻译字典补齐并增加资源键一致性自检。
8. 添加不触碰硬件的回归验证脚本/测试入口。
