[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Read-RepoFile([string]$relativePath) {
    $path = Join-Path $root $relativePath
    if (-not (Test-Path -LiteralPath $path)) { throw "缺少文件: $path" }
    return [System.IO.File]::ReadAllText($path)
}

function Assert-Contains([string]$relativePath, [string]$pattern, [string]$message) {
    $text = Read-RepoFile $relativePath
    if ($text -notmatch $pattern) { throw "失败: $message [$relativePath]" }
}

function Assert-NotContains([string]$relativePath, [string]$pattern, [string]$message) {
    $text = Read-RepoFile $relativePath
    if ($text -match $pattern) { throw "失败: $message [$relativePath]" }
}

# .NET 10 runtime safety
Assert-NotContains 'Source/AutoActions/Profiles/Actions/ProfileActionBase.cs' '\.BeginInvoke\s*\(' '动作日志不能使用已移除的委托 BeginInvoke'
Assert-NotContains 'Source/AutoActions.Displays/DisplayManagerBase.cs' '\.BeginInvoke\s*\(' '显示器异常回调不能使用已移除的委托 BeginInvoke'
Assert-Contains 'Source/AutoActions/Profiles/Actions/ProfileActionBase.cs' 'QueueUserWorkItem|Task\.Run' '动作日志必须通过现代线程池 API 调度'

# Profile graph and action validation
Assert-Contains 'Source/AutoActions/Profiles/Actions/ReferenceProfileAction.cs' 'HashSet<Guid>' 'Profile 引用检测必须有访问集合'
Assert-Contains 'Source/AutoActions/Profiles/Actions/ReferenceProfileAction.cs' 'visiting|visited' 'Profile 引用检测必须跟踪递归路径'
Assert-Contains 'Source/AutoActions/Profiles/Actions/AudioDeviceAction.cs' '!ChangePlayback(?:Device)?|!ChangeRecord(?:Device)?' '音频动作必须逐项验证已启用的设备'
Assert-Contains 'Source/AutoActions/Profiles/Actions/CloseProgramAction.cs' 'processFound\s*=\s*true' '关闭程序动作必须正确记录找到进程'
Assert-Contains 'Source/AutoActions.Displays/Display.cs' 'override int GetHashCode' 'Display 必须和 Equals 配套实现 GetHashCode'

# Process launching and cleanup
Assert-Contains 'Source/AutoActions/Profiles/Actions/RunProgramAction.cs' 'UseShellExecute' '运行程序动作必须显式处理 shell 类型文件'
Assert-Contains 'Source/AutoActions/Applications/ApplicationItem.cs' 'UseShellExecute' '应用启动必须显式处理 shell 类型文件'
Assert-Contains 'Source/AutoActions/Profiles/Actions/CloseProgramAction.cs' 'process\.Dispose\(\)' '关闭程序动作必须释放进程句柄'

# Updater must use PID/wait, not Process.StartInfo.WorkingDirectory
Assert-NotContains 'Source/AutoActions.Updater/Program.cs' 'StartInfo\.WorkingDirectory' '更新器不能从远程进程读取 StartInfo.WorkingDirectory'
Assert-Contains 'Source/AutoActions.Updater/Program.cs' 'WaitForExit' '更新器必须等待旧进程退出'
Assert-Contains 'Source/AutoActions/Globals.cs' 'Environment\.ProcessId|GetCurrentProcess\(\)\.Id' '主程序必须把自身 PID 传给更新器'

# Atomic settings and localization generator consistency
Assert-Contains 'Source/AutoActions/UserAppSettings.cs' 'File\.Replace|File\.Move' '配置必须通过临时文件替换写入'
Assert-Contains 'gen_zh.py' 'Language|LanguageAuto|RestartRequired' '简体中文生成器必须包含新增语言键'
Assert-Contains 'gen_zh_hant.py' 'Language|LanguageAuto|RestartRequired' '繁体中文生成器必须包含新增语言键'

# Reproducible native release
Assert-Contains 'Build.ps1' 'HDRController\.sln|HDRController\.vcxproj' '发布脚本必须处理 native HDRController'
Assert-Contains 'Build.ps1' 'HDRController\.dll' '发布脚本必须验证 native HDRController.dll'
Assert-Contains 'Source/AutoActions/AutoActions.csproj' 'Externals\\\$\(Platform\)|Externals/\$\(Platform\)' '主项目必须从明确的平台目录复制 native DLL'

Write-Host 'Action safety checks passed.' -ForegroundColor Green
