using System.Diagnostics;

namespace AutoActions.RegressionTests;

internal static class UpdaterProcessTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Updater.WaitsForExactPidWithoutTouchingSameNameProcess", WaitsForExactPid);
        yield return ("Updater.LegacyUpdateIgnoresSameNameProcessOutsideInstallation", LegacyUpdateIgnoresUnrelatedProcess);
        yield return ("Updater.ExitedPidDoesNotFallBackToKillingSameNameProcess", ExitedPidDoesNotFallBackToName);
    }

    private static void WaitsForExactPid()
    {
        using var fixture = new UpdaterTests.Fixture();
        string name = "UpdaterFixture_" + Guid.NewGuid().ToString("N");
        using var target = FixtureProcess.Start(fixture.Install, name);
        using var unrelated = FixtureProcess.Start(Path.Combine(fixture.Root, "unrelated"), name);
        fixture.Put("installed.txt", "old");
        fixture.Pack([("installed.txt", "new")]);
        Check.Equal(target.Handle.ProcessName, unrelated.Handle.ProcessName);
        Task update = Task.Run(() => UpdaterTests.Apply(fixture, name, target.Handle.Id));
        try
        {
            Task first = Task.WhenAny(update, Task.Delay(1600)).GetAwaiter().GetResult();
            if (first == update) update.GetAwaiter().GetResult();
            Check.False(update.IsCompleted, "The live target PID must gate installation, not a fixed sleep.");
            Check.False(target.Handle.HasExited, "Do not kill the target before its grace period expires.");
            Check.False(unrelated.Handle.HasExited, "Never kill a different installation with the same executable name.");
            Check.Equal("old", fixture.Read("installed.txt"), "Do not replace files while the target is alive.");
            target.Stop();
            update.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            Check.Equal("new", fixture.Read("installed.txt"));
            Check.False(unrelated.Handle.HasExited);
        }
        finally
        {
            target.Stop();
            unrelated.Stop();
            Check.True(SpinWait.SpinUntil(() => update.IsCompleted, TimeSpan.FromSeconds(5)), "Updater did not stop using its temporary fixture.");
        }
    }

    private static void LegacyUpdateIgnoresUnrelatedProcess()
    {
        using var fixture = new UpdaterTests.Fixture();
        string name = "UpdaterFixture_" + Guid.NewGuid().ToString("N");
        using var unrelated = FixtureProcess.Start(Path.Combine(fixture.Root, "unrelated"), name);
        fixture.Pack([("installed.txt", "new")]);
        UpdaterTests.Apply(fixture, name);
        Check.False(unrelated.Handle.HasExited, "The legacy no-PID path must compare executable paths, not process names alone.");
        Check.Equal("new", fixture.Read("installed.txt"));
    }

    private static void ExitedPidDoesNotFallBackToName()
    {
        using var fixture = new UpdaterTests.Fixture();
        string name = "UpdaterFixture_" + Guid.NewGuid().ToString("N");
        using var target = FixtureProcess.Start(fixture.Install, name);
        int exitedPid = target.Handle.Id;
        target.Stop();
        using var unrelated = FixtureProcess.Start(Path.Combine(fixture.Root, "unrelated"), name);
        fixture.Pack([("installed.txt", "new")]);
        UpdaterTests.Apply(fixture, name, exitedPid);
        Check.False(unrelated.Handle.HasExited, "An exited PID must not cause a fallback to a namesake process.");
        Check.Equal("new", fixture.Read("installed.txt"));
    }

    private sealed class FixtureProcess : IDisposable
    {
        public Process Handle { get; }
        private FixtureProcess(Process handle) => Handle = handle;

        public static FixtureProcess Start(string directory, string name)
        {
            Directory.CreateDirectory(directory);
            string assembly = typeof(UpdaterProcessTests).Assembly.Location;
            string apphost = Path.ChangeExtension(assembly, ".exe");
            Check.True(File.Exists(apphost), "Build the regression project with its Windows apphost before running process tests.");
            foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(assembly)!))
                File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));
            string executable = Path.Combine(directory, name + ".exe");
            File.Copy(apphost, executable);
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = directory
            };
            start.ArgumentList.Add("--fixture");
            start.ArgumentList.Add("wait");
            Process child = Process.Start(start) ?? throw new InvalidOperationException("Could not start owned updater fixture.");
            if (child.WaitForExit(250))
            {
                string error = child.StandardError.ReadToEnd();
                child.Dispose();
                throw new InvalidOperationException("The wait fixture exited during startup: " + error);
            }
            return new FixtureProcess(child);
        }

        public void Stop()
        {
            if (!Handle.HasExited) Handle.Kill();
            Check.True(Handle.WaitForExit(5000), "Owned fixture process did not exit.");
        }

        public void Dispose()
        {
            try { Stop(); }
            finally { Handle.Dispose(); }
        }
    }
}
