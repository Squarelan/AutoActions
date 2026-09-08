using System.IO.Compression;
using AutoActions.Updater;

namespace AutoActions.RegressionTests;

internal static class UpdaterProgressTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Updater.ProgressUsesActualBackupInstallAndCleanupCounts", FileProgress);
        yield return ("Updater.InvalidRequestReportsFailureWithoutStartingUi", InvalidRequest);
        yield return ("Updater.RestartFailureDoesNotClaimInstallRolledBack", RestartFailure);
    }

    private static void FileProgress()
    {
        using var fixture = new UpdaterTests.Fixture();
        fixture.Put("app.txt", "old");
        fixture.Put("obsolete.dll", "old dependency");
        fixture.Put("UserSettings.json", "keep settings");
        fixture.Pack([("app.txt", "new"), ("nested/data.txt", "new data")], ["obsolete.dll"]);
        string payload = Path.Combine(fixture.Staging, "payload");
        ZipFile.ExtractToDirectory(fixture.Archive, payload);
        var transaction = new UpdateTransaction(fixture.Install, payload, fixture.Staging,
            UpdateData.LoadFromFile(Path.Combine(payload, "UpdateData.json")));
        var updates = new List<UpdateProgress>();
        transaction.Apply(updates.Add);
        foreach (var expected in new[] { (UpdateStage.BackingUp, 3L), (UpdateStage.Installing, 2L), (UpdateStage.CleaningLegacy, 1L) })
        {
            UpdateProgress final = updates.Last(update => update.Stage == expected.Item1);
            Check.Equal(expected.Item2, final.Completed);
            Check.Equal<long?>(expected.Item2, final.Total);
        }
        Check.True(updates.All(update => update.Total is null || update.Completed >= 0 && update.Completed <= update.Total));
        Check.Equal("new", fixture.Read("app.txt"));
        Check.Equal("keep settings", fixture.Read("UserSettings.json"));
        Check.False(File.Exists(Path.Combine(fixture.Install, "obsolete.dll")));
    }

    private static void InvalidRequest()
    {
        var updates = new List<UpdateProgress>();
        UpdateResult result = AutoActions.Updater.Program.Run([], new Recorder(updates));
        Check.Equal(1, result.ExitCode);
        Check.True(result.Error is ArgumentException);
        Check.False(result.FilesInstalled);
        Check.False(result.ApplicationStarted);
        Check.Equal(UpdateStage.Preparing, result.Stage);
        Check.Equal(UpdateStage.Failed, updates.Last().Stage);
        Check.False(updates.Any(update => update.Stage == UpdateStage.Completed));
    }

    private static void RestartFailure()
    {
        using var fixture = new UpdaterTests.Fixture();
        fixture.Put("app.txt", "old");
        fixture.Pack([("app.txt", "new")]);
        var updates = new List<UpdateProgress>();
        UpdateResult result = AutoActions.Updater.Program.Run(
            ["false", fixture.Archive, fixture.Install, "MissingUpdaterUiFixture_" + Guid.NewGuid().ToString("N")], new Recorder(updates));
        Check.Equal(1, result.ExitCode);
        Check.True(result.Error is FileNotFoundException);
        Check.True(result.FilesInstalled);
        Check.False(result.ApplicationStarted);
        Check.Equal(UpdateStage.Restarting, result.Stage);
        Check.Equal("new", fixture.Read("app.txt"));
        Check.Equal(UpdateStage.Failed, updates.Last().Stage);
        Check.False(updates.Any(update => update.Stage == UpdateStage.Completed));
    }

    private sealed class Recorder(List<UpdateProgress> updates) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value) => updates.Add(value);
    }
}
