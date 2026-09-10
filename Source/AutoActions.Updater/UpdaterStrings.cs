#nullable enable
using System;
using System.Globalization;
using System.Resources;

namespace AutoActions.Updater;

public static class UpdaterStrings
{
    public const string LanguageEnvironmentVariable = "AUTOACTIONS_UPDATER_LANGUAGE";
    internal static readonly ResourceManager ResourceManager = new("AutoActions.Updater.Resources.UpdaterStrings", typeof(UpdaterStrings).Assembly);

    internal static void InitializeLanguage()
    {
        string? language = Environment.GetEnvironmentVariable(LanguageEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(language)) return;
        try
        {
            CultureInfo culture = CultureInfo.GetCultureInfo(language);
            CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CreateSpecificCulture(culture.Name);
        }
        catch (CultureNotFoundException)
        {
            // A stale or invalid inherited language must not prevent an update from starting.
        }
    }

    private static string Get(string name) => ResourceManager.GetString(name, CultureInfo.CurrentUICulture)
        ?? throw new MissingManifestResourceException($"Missing updater string: {name}");

    internal static string Format(string format, params object[] values) => string.Format(CultureInfo.CurrentCulture, format, values);

    public static string WindowTitle => Get(nameof(WindowTitle));
    public static string UpdatingHeading => Get(nameof(UpdatingHeading));
    public static string UpdatingSummary => Get(nameof(UpdatingSummary));
    public static string InstallationLabel => Get(nameof(InstallationLabel));
    public static string NotSpecified => Get(nameof(NotSpecified));
    public static string Preparing => Get(nameof(Preparing));
    public static string Downloading => Get(nameof(Downloading));
    public static string Extracting => Get(nameof(Extracting));
    public static string WaitingForExit => Get(nameof(WaitingForExit));
    public static string BackingUp => Get(nameof(BackingUp));
    public static string Installing => Get(nameof(Installing));
    public static string CleaningLegacy => Get(nameof(CleaningLegacy));
    public static string Restarting => Get(nameof(Restarting));
    public static string CleaningTemporary => Get(nameof(CleaningTemporary));
    public static string Completed => Get(nameof(Completed));
    public static string Failed => Get(nameof(Failed));
    public static string Processing => Get(nameof(Processing));
    public static string WaitingProgress => Get(nameof(WaitingProgress));
    public static string ProgressAutomationName => Get(nameof(ProgressAutomationName));
    public static string ErrorHeading => Get(nameof(ErrorHeading));
    public static string ErrorDetailsAutomationName => Get(nameof(ErrorDetailsAutomationName));
    public static string ErrorDetailsHelp => Get(nameof(ErrorDetailsHelp));
    public static string UpdatingFooter => Get(nameof(UpdatingFooter));
    public static string CopyDetails => Get(nameof(CopyDetails));
    public static string Close => Get(nameof(Close));
    public static string IdleHeading => Get(nameof(IdleHeading));
    public static string IdleSummary => Get(nameof(IdleSummary));
    public static string IdleFooter => Get(nameof(IdleFooter));
    public static string ByteUnit => Get(nameof(ByteUnit));
    public static string BytesUnit => Get(nameof(BytesUnit));
    public static string FileUnit => Get(nameof(FileUnit));
    public static string FilesUnit => Get(nameof(FilesUnit));
    public static string ProgressKnown => Get(nameof(ProgressKnown));
    public static string ProgressUnknownTotal => Get(nameof(ProgressUnknownTotal));
    public static string IncompleteHeading => Get(nameof(IncompleteHeading));
    public static string IncompleteOutcome => Get(nameof(IncompleteOutcome));
    public static string StartedWithErrorOutcome => Get(nameof(StartedWithErrorOutcome));
    public static string RestartFailedOutcome => Get(nameof(RestartFailedOutcome));
    public static string InstalledWithErrorOutcome => Get(nameof(InstalledWithErrorOutcome));
    public static string FailureSummary => Get(nameof(FailureSummary));
    public static string ErrorDetailsFormat => Get(nameof(ErrorDetailsFormat));
    public static string NoErrorDetails => Get(nameof(NoErrorDetails));
    public static string FailedFooter => Get(nameof(FailedFooter));
    public static string CopiedStatus => Get(nameof(CopiedStatus));
    public static string ClipboardUnavailable => Get(nameof(ClipboardUnavailable));
    public static string StartupError => Get(nameof(StartupError));
}
