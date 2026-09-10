using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text;
using System.Windows.Automation;
using AutoActions.Info.Github;
using AutoActions.Updater;

namespace AutoActions.RegressionTests;

internal static class UpdaterLocalizationTests
{
    private sealed record Texts(string Culture, string Title, string Idle, string Close, string Copy,
        string Downloading, string Failed, string RestartFailed, string ProgressName);

    private static readonly Texts[] Languages =
    [
        new("en", "AutoActions Update", "Start the update from AutoActions", "Close", "Copy details",
            "Downloading or reading the update", "Update incomplete", "The files were updated, but AutoActions could not start.", "Current stage progress"),
        new("de", "AutoActions-Aktualisierung", "Aktualisierung über AutoActions starten", "Schließen", "Details kopieren",
            "Update herunterladen oder lesen", "Aktualisierung nicht abgeschlossen", "Die Dateien wurden aktualisiert, aber AutoActions konnte nicht gestartet werden.", "Fortschritt des aktuellen Schritts"),
        new("zh-Hans", "AutoActions 更新", "请从主程序发起升级", "关闭", "复制详情",
            "下载或读取更新包", "更新未完成", "程序文件已更新，但 AutoActions 启动失败。", "当前阶段进度"),
        new("zh-Hant", "AutoActions 更新", "請從主程式啟動更新", "關閉", "複製詳細資料",
            "下載或讀取更新套件", "更新未完成", "程式檔案已更新，但 AutoActions 啟動失敗。", "目前階段進度")
    ];

    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (Texts text in Languages)
        {
            yield return ($"Updater.Localization.launch_inherits_{text.Culture}", () => LaunchLanguage(text.Culture));
            foreach (bool dark in new[] { false, true })
            foreach (int width in new[] { 620, 520 })
            {
                yield return ($"Updater.Localization.{text.Culture}.{(dark ? "dark" : "light")}.{width}",
                    () => RenderLanguage(text, dark, width, false));
                yield return ($"Updater.Localization.{text.Culture}.{(dark ? "dark" : "light")}.{width}.progress",
                    () => RenderLanguage(text, dark, width, true));
            }
            yield return ($"Updater.Localization.resource_completeness_{text.Culture}", () => ResourceCompleteness(text.Culture));
        }
        yield return ("Updater.Localization.startup_uses_inherited_language", () => InitializeLanguage("zh-Hant", "zh-Hant"));
        yield return ("Updater.Localization.standalone_keeps_system_language", () => InitializeLanguage(null, "de-DE"));
        yield return ("Updater.Localization.invalid_override_keeps_system_language", () => InitializeLanguage("not a culture", "de-DE"));
        yield return ("Updater.Localization.region_specific_traditional_chinese", () => InitializeLanguage("zh-HK", "zh-HK"));
        yield return ("Updater.Localization.unsupported_language_uses_english", () => InitializeLanguage("fr-FR", "fr-FR"));
    }

    private static void LaunchLanguage(string culture)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        const string url = "https://example.invalid/update.zip";
        var data = new GitHubData("fixture", new Version(1, 0, 0), DateTime.UnixEpoch, url, url, url);
        var start = Globals.CreateUpdaterStartInfo(data, @"C:\Fixture\Update", @"C:\Fixture");
        Check.True(start.Environment.TryGetValue("AUTOACTIONS_UPDATER_LANGUAGE", out string? actual),
            "The updater child must inherit the language selected in AutoActions.");
        Check.Equal(culture, actual);
        Check.Equal(5, start.ArgumentList.Count, "Language must not change the legacy updater argument protocol.");
    }

    private static void RenderLanguage(Texts text, bool dark, int width, bool busy)
    {
        using var directory = new TestDirectory();
        using var surface = new FluentTestSurface(dark, width, width == 620 ? 460 : 360, width == 620 ? 1 : 1.5);
        LanguageOption.ApplyLanguage(text.Culture);
        var window = UpdaterSurfaceTests.Mount(surface, dark,
            busy ? ["false", "unused-fixture.zip", directory.Path, "UnusedFixture"] : []);
        string prefix = $"updater-{text.Culture}-{(dark ? "dark" : "light")}-{width}";
        try
        {
            Check.Equal(text.Title, window.Title, "Updater title must use the selected UI language.");
            Check.Equal(text.Close, (string)window.CloseButton.Content);
            Check.Equal(text.Copy, (string)window.CopyErrorButton.Content);
            Check.Equal(text.ProgressName, AutomationProperties.GetName(window.StageProgress));
            if (!busy)
            {
                Check.Equal(text.Idle, window.HeadingText.Text);
                surface.AssertVisible(window.HeadingText, "Localized idle heading");
                surface.AssertVisible(window.CloseButton, "Localized close button");
                surface.Capture(prefix + "-idle");
                return;
            }
            var stages = new HashSet<string>(StringComparer.Ordinal);
            foreach (UpdateStage stage in Enum.GetValues<UpdateStage>())
            {
                window.ApplyProgress(new UpdateProgress(stage, "Example.dll", 1024, 4096));
                Check.True(stages.Add(window.StageText.Text), $"Each update stage needs a distinct localized label: {stage}.");
                Check.Equal(25d, window.StageProgress.Value);
                Check.True(window.IsBusy, "Progress messages must not close or unlock a busy updater.");
            }
            window.ApplyProgress(new UpdateProgress(UpdateStage.Downloading, "Example.zip", 1024, 4096));
            Check.Equal(text.Downloading, window.StageText.Text);
            Check.True(window.ProgressText.Text.Contains(1024L.ToString("N0", CultureInfo.CurrentCulture)),
                "Progress counts must use the selected language's number formatting.");
            surface.Capture(prefix + "-progress");
            window.ApplyProgress(new UpdateProgress(UpdateStage.Downloading, Completed: 1));
            Check.True(window.StageProgress.IsIndeterminate);
            Check.False(window.ProgressText.Text.Contains('{'), "Progress format placeholders must be expanded.");
            surface.Capture(prefix + "-unknown");
            var error = new IOException("Original technical message: Example.dll", new UnauthorizedAccessException("Access denied fixture"));
            window.Complete(new UpdateResult(1, error, UpdateStage.Restarting, true, false));
            Check.Equal(text.Failed, window.HeadingText.Text);
            Check.True(window.SummaryText.Text.StartsWith(text.RestartFailed, StringComparison.Ordinal));
            Check.True(window.ErrorDetails.Text.Contains(error.ToString()), "Keep the original diagnostic exception and stack trace.");
            Check.True(window.CloseButton.IsEnabled && window.CopyErrorButton.IsVisible);
            surface.Refresh();
            surface.AssertVisible(window.CloseButton, "Localized failure close button");
            surface.AssertVisible(window.CopyErrorButton, "Localized copy details button");
            surface.Capture(prefix + "-failure");
            window.BodyScrollViewer.ScrollToBottom();
            surface.Refresh();
            surface.AssertVisible(window.ErrorDetails, "Localized scrollable technical details");
            surface.Capture(prefix + "-details");
        }
        finally
        {
            if (window.IsBusy) window.Complete(new UpdateResult(1, null, UpdateStage.Preparing, false, false));
        }
    }

    private static void ResourceCompleteness(string language)
    {
        ResourceSet neutral = UpdaterStrings.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        ResourceSet localized = UpdaterStrings.ResourceManager.GetResourceSet(
            language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language), true, false)
            ?? throw new InvalidOperationException($"Missing updater satellite resource for {language}.");
        foreach (DictionaryEntry entry in neutral)
        {
            string key = (string)entry.Key;
            string? translation = localized.GetString(key);
            Check.False(string.IsNullOrWhiteSpace(translation), $"Missing {language} updater translation: {key}.");
            Check.Equal(CompositeFormat.Parse((string)entry.Value!).MinimumArgumentCount,
                CompositeFormat.Parse(translation!).MinimumArgumentCount, $"Format arguments changed for {language}/{key}.");
        }
    }

    private static void InitializeLanguage(string? requested, string expected)
    {
        string? previous = Environment.GetEnvironmentVariable(UpdaterStrings.LanguageEnvironmentVariable);
        try
        {
            LanguageOption.ApplyLanguage("de-DE");
            Environment.SetEnvironmentVariable(UpdaterStrings.LanguageEnvironmentVariable, requested);
            UpdaterStrings.InitializeLanguage();
            Check.Equal(expected, CultureInfo.CurrentUICulture.Name);
            Check.Equal(expected, Task.Run(() => CultureInfo.CurrentUICulture.Name).GetAwaiter().GetResult());
            if (expected is "zh-Hant" or "zh-HK") Check.Equal("請從主程式啟動更新", UpdaterStrings.IdleHeading);
            if (expected == "fr-FR") Check.Equal("Start the update from AutoActions", UpdaterStrings.IdleHeading);
        }
        finally { Environment.SetEnvironmentVariable(UpdaterStrings.LanguageEnvironmentVariable, previous); }
    }
}
