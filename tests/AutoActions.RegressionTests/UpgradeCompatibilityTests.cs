using AutoActions.Profiles.Actions;

namespace AutoActions.RegressionTests;

internal static class UpgradeCompatibilityTests
{
    private static readonly string[] LegacyOnly =
    [
        "AutoActions.Core.dll", "AutoActions.Updater.exe.config", "CodectoryCore.dll",
        "CodectoryCore.Logging.dll", "CodectoryCore.Windows.dll", "CodectoryCore.Windows.FileSystem.dll",
        "GithubSharp.Core.dll", "GithubSharp.Plugins.CacheProviders.ApplicationCacher.dll",
        "GithubSharp.Plugins.CacheProviders.WebCache.dll", "GithubSharp.Plugins.LogProviders.SimpleLogProvider.dll",
        "Microsoft.Management.Infrastructure.dll", "System.Management.Automation.dll", "System.Windows.Interactivity.dll"
    ];

    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("UpgradeCompatibility.EmptyManifestPreservesLegacyFilesAndUserData", () => Apply(false));
        yield return ("UpgradeCompatibility.ExplicitCleanupPreservesUserData", () => Apply(true));
        yield return ("UpgradeCompatibility.Reads1102TypedSettingsWithoutRunningActions", ReadLegacySettings);
        yield return ("UpgradeCompatibility.ShippedManifestCleansLegacyProgramFilesOnly", ShippedManifest);
    }

    private static void Apply(bool cleanup)
    {
        using var fixture = new UpdaterTests.Fixture();
        string[] retained =
        [
            "UserSettings.json", "UserSettings.xml", "Backup_Settings_20260908000000000.json",
            "AutoActions.log", "custom/keep.txt", "Update/AutoActions.Updater.exe", "Update/UserSettings.json"
        ];
        foreach (string file in LegacyOnly.Concat(retained)) fixture.Put(file, "keep:" + file);
        const string oldManifest = "{\"$type\":\"AutoActions.Updater.UpdateData, AutoActions.Updater\",\"FilesToDelete\":[]}";
        fixture.Put("UpdateData.json", oldManifest);
        fixture.Pack([("app.txt", "new-app")], cleanup ? LegacyOnly : []);
        UpdaterTests.Apply(fixture);
        Check.Equal("new-app", fixture.Read("app.txt"));
        foreach (string file in LegacyOnly)
        {
            Check.Equal(!cleanup, File.Exists(Path.Combine(fixture.Install, file)), file);
            if (!cleanup) Check.Equal("keep:" + file, fixture.Read(file));
        }
        foreach (string file in retained) Check.Equal("keep:" + file, fixture.Read(file));
        Check.Equal(oldManifest, fixture.Read("UpdateData.json"), "The payload manifest is not installed or implicitly cleaned.");
    }

    private static void ShippedManifest()
    {
        string source = SourceManifestPath();
        var manifest = AutoActions.Updater.UpdateData.LoadFromFile(source);
        using var fixture = new UpdaterTests.Fixture();
        string[] obsolete = [.. LegacyOnly, "UpdateData.json"];
        foreach (string name in obsolete) fixture.Put(name, "old-program-file");
        fixture.Put("UserSettings.json", "user-settings");
        fixture.Put("AutoActions.log", "user-log");
        fixture.Put("custom/keep.txt", "user-custom-file");
        fixture.Pack([("app.txt", "new-app")], manifest.FilesToDelete.ToArray());
        UpdaterTests.Apply(fixture);
        foreach (string name in obsolete) Check.False(File.Exists(Path.Combine(fixture.Install, name)), name);
        Check.Equal("user-settings", fixture.Read("UserSettings.json"));
        Check.Equal("user-log", fixture.Read("AutoActions.log"));
        Check.Equal("user-custom-file", fixture.Read("custom/keep.txt"));
        Check.True(manifest.FilesToDelete.All(name => Path.GetFileName(name) == name), "The legacy updater accepts flat file names only.");
    }
    private static string SourceManifestPath([System.Runtime.CompilerServices.CallerFilePath] string caller = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(caller)!, "..", "..", "Source", "AutoActions", "UpdateData.json"));
    private static void ReadLegacySettings()
    {
        using var directory = new TestDirectory();
        string path = Path.Combine(directory.Path, "UserSettings.json");
        const string legacy = """
            {
              "$type": "AutoActions.UserAppSettings, AutoActions",
              "Language": "zh-Hans", "AutoStart": false, "AutoUpdate": false,
              "CheckForNewVersion": false, "GlobalAutoActions": false,
              "ApplicationProfiles": [{
                "$type": "AutoActions.Profiles.Profile, AutoActions",
                "GUID": "ef1b5678-540f-4bfa-adfb-e10ce30505d3", "Name": "1.10.2 配置夹具",
                "ApplicationStarted": [{
                  "$type": "AutoActions.Profiles.Actions.RunProgramAction, AutoActions",
                  "FilePath": "C:\\UpgradeFixture\\AutoHDR tools\\never-run.exe",
                  "Arguments": "--do-not-run", "WaitForEnd": false
                }],
                "ApplicationClosed": [], "ApplicationGotFocus": [], "ApplicationLostFocus": []
              }],
              "ApplicationProfileAssignments": [], "Displays": [], "ActionShortcuts": []
            }
            """;
        File.WriteAllText(path, legacy);
        UserAppSettings settings = UserAppSettings.ReadSettings(path);
        Check.Equal(legacy, File.ReadAllText(path), "Deserialization must not rewrite the source configuration.");
        Check.Equal("zh-Hans", settings.Language);
        Check.False(settings.AutoUpdate);
        Check.False(settings.GlobalAutoActions);
        Check.Equal(Guid.Parse("ef1b5678-540f-4bfa-adfb-e10ce30505d3"), settings.ApplicationProfiles[0].GUID);
        Check.True(settings.ApplicationProfiles[0].ApplicationStarted[0] is RunProgramAction);
        var action = (RunProgramAction)settings.ApplicationProfiles[0].ApplicationStarted[0];
        Check.Equal(@"C:\UpgradeFixture\AutoHDR tools\never-run.exe", action.FilePath);
        Check.Equal("--do-not-run", action.Arguments);
        UserAppSettings.SaveSettings(settings, path);
        var restored = UserAppSettings.ReadSettings(path);
        Check.Equal(settings.ApplicationProfiles[0].GUID, restored.ApplicationProfiles[0].GUID);
        Check.Equal(action.FilePath, ((RunProgramAction)restored.ApplicationProfiles[0].ApplicationStarted[0]).FilePath);
    }
}