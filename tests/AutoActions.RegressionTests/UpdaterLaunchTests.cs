using AutoActions.Info.Github;

namespace AutoActions.RegressionTests;

internal static class UpdaterLaunchTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Updater.client_passes_pid_and_preserves_argument_boundaries", () =>
        {
            const string url = "https://example.invalid/releases/package.zip?label=quoted value";
            var data = new GitHubData("fixture", new Version(1, 0, 0), DateTime.UnixEpoch, url, url, url);
            const string staging = @"C:\AutoActions fixture\Update";
            const string installation = @"C:\AutoActions fixture\";
            var info = Globals.CreateUpdaterStartInfo(data, staging, installation);
            Check.False(info.UseShellExecute);
            Check.Equal(5, info.ArgumentList.Count, "The updater must receive a fifth, exact caller PID argument.");
            Check.Equal("true", info.ArgumentList[0]);
            Check.Equal(url, info.ArgumentList[1]);
            Check.Equal(@"C:\AutoActions fixture", info.ArgumentList[2]);
            Check.Equal(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), info.ArgumentList[4]);
            Check.Equal(Path.Combine(staging, "AutoActions.Updater.exe"), info.FileName);
        });
    }
}
