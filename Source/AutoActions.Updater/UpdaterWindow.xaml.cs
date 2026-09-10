#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;
using CodectoryCore.UI.Wpf;
using Wpf.Ui.Appearance;

namespace AutoActions.Updater;

internal partial class UpdaterWindow : MainWindowBase
{
    private bool completed;
    internal bool IsBusy { get; private set; }
    internal UpdateStage CurrentStage { get; private set; } = UpdateStage.Preparing;

    internal UpdaterWindow(string[] args)
    {
        InitializeComponent();
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.IetfLanguageTag);
        if (ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark)
            WindowBackgroundManager.ApplyDarkThemeToWindow(this);
        else
            WindowBackgroundManager.RemoveDarkThemeFromWindow(this);
        IsBusy = args.Length != 0;
        InstallationText.Text = args.Length > 2 ? args[2] : UpdaterStrings.NotSpecified;
        if (!IsBusy)
        {
            HeadingText.Text = UpdaterStrings.IdleHeading;
            SummaryText.Text = UpdaterStrings.IdleSummary;
            InstallationPanel.Visibility = ProgressPanel.Visibility = Visibility.Collapsed;
            FooterText.Text = UpdaterStrings.IdleFooter;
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
        bool single = (progress.Total ?? count) == 1;
        string unit = progress.Stage == UpdateStage.Downloading
            ? single ? UpdaterStrings.ByteUnit : UpdaterStrings.BytesUnit
            : single ? UpdaterStrings.FileUnit : UpdaterStrings.FilesUnit;
        StageProgress.IsIndeterminate = progress.Total is not > 0;
        StageProgress.Value = progress.Total is > 0 ? Math.Clamp(100d * count / progress.Total.Value, 0, 100) : 0;
        ProgressText.Text = progress.Total is > 0
            ? UpdaterStrings.Format(UpdaterStrings.ProgressKnown, count, progress.Total.Value, unit)
            : count > 0 ? UpdaterStrings.Format(UpdaterStrings.ProgressUnknownTotal, count, unit) : UpdaterStrings.WaitingProgress;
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
        HeadingText.Text = UpdaterStrings.IncompleteHeading;
        string outcome = !result.FilesInstalled ? UpdaterStrings.IncompleteOutcome
            : result.ApplicationStarted ? UpdaterStrings.StartedWithErrorOutcome
            : result.Stage == UpdateStage.Restarting ? UpdaterStrings.RestartFailedOutcome
            : UpdaterStrings.InstalledWithErrorOutcome;
        SummaryText.Text = UpdaterStrings.Format(UpdaterStrings.FailureSummary, outcome, StageName(result.Stage));
        ErrorDetails.Text = UpdaterStrings.Format(UpdaterStrings.ErrorDetailsFormat, StageName(result.Stage),
            result.Stage, result.ExitCode, result.Error?.ToString() ?? UpdaterStrings.NoErrorDetails);
        StageProgress.IsIndeterminate = false;
        ProgressPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = CopyErrorButton.Visibility = Visibility.Visible;
        FooterText.Text = UpdaterStrings.FailedFooter;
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
            CopyStatusText.Text = UpdaterStrings.CopiedStatus;
        }
        catch (ExternalException)
        {
            CopyStatusText.Text = UpdaterStrings.ClipboardUnavailable;
        }
        CopyStatusText.Visibility = Visibility.Visible;
    }

    private static string StageName(UpdateStage stage) => stage switch
    {
        UpdateStage.Preparing => UpdaterStrings.Preparing,
        UpdateStage.Downloading => UpdaterStrings.Downloading,
        UpdateStage.Extracting => UpdaterStrings.Extracting,
        UpdateStage.WaitingForExit => UpdaterStrings.WaitingForExit,
        UpdateStage.BackingUp => UpdaterStrings.BackingUp,
        UpdateStage.Installing => UpdaterStrings.Installing,
        UpdateStage.CleaningLegacy => UpdaterStrings.CleaningLegacy,
        UpdateStage.Restarting => UpdaterStrings.Restarting,
        UpdateStage.CleaningTemporary => UpdaterStrings.CleaningTemporary,
        UpdateStage.Completed => UpdaterStrings.Completed,
        UpdateStage.Failed => UpdaterStrings.Failed,
        _ => UpdaterStrings.Processing
    };
}
