#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using CodectoryCore.UI.Wpf;

namespace AutoActions.Updater;

internal partial class UpdaterWindow : MainWindowBase
{
    private bool completed;
    internal bool IsBusy { get; private set; }
    internal UpdateStage CurrentStage { get; private set; } = UpdateStage.Preparing;

    internal UpdaterWindow(string[] args)
    {
        InitializeComponent();
        IsBusy = args.Length != 0;
        InstallationText.Text = args.Length > 2 ? args[2] : "未指定";
        if (!IsBusy)
        {
            HeadingText.Text = "请从主程序发起升级";
            SummaryText.Text = "请在 AutoActions 中检查更新并开始升级。直接打开升级器不会下载或修改任何文件。";
            InstallationPanel.Visibility = ProgressPanel.Visibility = Visibility.Collapsed;
            FooterText.Text = "未执行任何更新。";
        }
        UpdateCloseAvailability();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        UpdateCloseAvailability();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (IsBusy) e.Cancel = true;
    }

    internal void ApplyProgress(UpdateProgress progress)
    {
        Dispatcher.VerifyAccess();
        if (completed || !IsBusy) return;
        if (progress.Stage is not (UpdateStage.Completed or UpdateStage.Failed)) CurrentStage = progress.Stage;
        StageText.Text = StageName(progress.Stage);
        ItemText.Text = progress.Item ?? string.Empty;
        ItemText.Visibility = string.IsNullOrEmpty(progress.Item) ? Visibility.Collapsed : Visibility.Visible;
        long count = Math.Max(0, progress.Completed);
        string unit = progress.Stage == UpdateStage.Downloading ? "字节" : "个文件";
        StageProgress.IsIndeterminate = progress.Total is not > 0;
        StageProgress.Value = progress.Total is > 0 ? Math.Clamp(100d * count / progress.Total.Value, 0, 100) : 0;
        ProgressText.Text = progress.Total is > 0
            ? $"{count:N0} / {progress.Total.Value:N0} {unit}（当前阶段）"
            : count > 0 ? $"已处理 {count:N0} {unit}（总量未知）" : "正在处理，请稍候…";
    }

    internal void Complete(UpdateResult result)
    {
        Dispatcher.VerifyAccess();
        if (completed) return;
        completed = true;
        IsBusy = false;
        UpdateCloseAvailability();
        if (result.ExitCode == 0)
        {
            Close();
            return;
        }
        CurrentStage = result.Stage;
        HeadingText.Text = "更新未完成";
        string outcome = !result.FilesInstalled ? "升级未完成，请查看错误详情。"
            : result.ApplicationStarted ? "程序文件已更新，AutoActions 已启动，但后续步骤失败。"
            : result.Stage == UpdateStage.Restarting ? "程序文件已更新，但 AutoActions 启动失败。"
            : "程序文件已更新，但 AutoActions 尚未启动，后续步骤失败。";
        SummaryText.Text = $"{outcome}\n失败阶段：{StageName(result.Stage)}。";
        ErrorDetails.Text = $"失败阶段：{StageName(result.Stage)} ({result.Stage})\n退出码：{result.ExitCode}\n\n"
            + (result.Error?.ToString() ?? "未提供技术错误详情。");
        StageProgress.IsIndeterminate = false;
        ProgressPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = CopyErrorButton.Visibility = Visibility.Visible;
        FooterText.Text = "可复制错误详情后关闭。";
    }

    private void UpdateCloseAvailability()
    {
        if (CloseButton != null) CloseButton.IsEnabled = !IsBusy;
        if (Template?.FindName("FluentTitleBar", this) is Wpf.Ui.Controls.TitleBar titleBar)
            titleBar.ShowClose = !IsBusy;
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void CopyError(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(ErrorDetails.Text);
            CopyStatusText.Text = "错误详情已复制。";
        }
        catch (ExternalException)
        {
            CopyStatusText.Text = "剪贴板暂不可用，请在详情中选择文本并按 Ctrl+C 复制。";
        }
        CopyStatusText.Visibility = Visibility.Visible;
    }

    private static string StageName(UpdateStage stage) => stage switch
    {
        UpdateStage.Preparing => "准备更新",
        UpdateStage.Downloading => "下载或读取更新包",
        UpdateStage.Extracting => "解压更新包",
        UpdateStage.WaitingForExit => "等待 AutoActions 退出",
        UpdateStage.BackingUp => "备份当前文件",
        UpdateStage.Installing => "替换程序文件",
        UpdateStage.CleaningLegacy => "清理旧文件",
        UpdateStage.Restarting => "重新启动 AutoActions",
        UpdateStage.CleaningTemporary => "清理临时文件",
        UpdateStage.Completed => "正在确认更新结果",
        UpdateStage.Failed => "正在整理错误信息",
        _ => "正在处理更新"
    };
}
