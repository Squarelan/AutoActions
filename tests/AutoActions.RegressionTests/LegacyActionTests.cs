using System.Diagnostics;
using System.Runtime.InteropServices;
using AutoActions.Profiles.Actions;

namespace AutoActions.RegressionTests;

internal static class LegacyActionTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("LegacyAction.handle_probe_preserves_operation_failure", () =>
        {
            int calls = 0;
            var failure = new InvalidOperationException("original operation failure");
            var actual = Check.Throws<InvalidOperationException>(() => AssertNoHandleGrowth(() =>
            {
                if (++calls == 1) return;
                GC.Collect();
                GC.Collect();
                throw failure;
            }));
            Check.True(ReferenceEquals(failure, actual), $"Probe cleanup hid the original failure: {actual.Message}");
        });
        yield return ("LegacyAction.close_found_process_is_not_reported_missing", () =>
        {
            using var fixture = new OwnedProgram();
            using var process = StartOwned(fixture);
            using var missing = new ManualResetEventSlim();
            var action = new CloseProgramAction { ProcessName = OwnedName(fixture), Force = true };
            action.NewLog = (_, entry) =>
            {
                if (entry.Content.Contains("not found", StringComparison.OrdinalIgnoreCase)) missing.Set();
            };
            var result = action.RunAction(ApplicationChangedType.Closed);
            Check.True(result.Success, "Closing the matching owned process should succeed.");
            Check.True(process.WaitForExit(5000));
            Check.False(missing.Wait(TimeSpan.FromSeconds(1)), "A process that was found and closed must not also be logged as missing.");
        });
        yield return ("LegacyAction.close_matches_name_and_exe_suffix_case_insensitively", () =>
        {
            using var fixture = new OwnedProgram();
            using var process = StartOwned(fixture);
            var action = new CloseProgramAction { ProcessName = OwnedName(fixture).ToUpperInvariant() + ".EXE", Force = true };
            Check.True(action.RunAction(ApplicationChangedType.Closed).Success);
            Check.True(process.WaitForExit(5000), "The uniquely named owned fixture should be closed despite different casing.");
        });
        yield return ("LegacyAction.close_without_force_keeps_windowless_fixture_alive", () =>
        {
            using var fixture = new OwnedProgram();
            using var process = StartOwned(fixture);
            var action = new CloseProgramAction { ProcessName = OwnedName(fixture), Force = false };
            Check.False(action.RunAction(ApplicationChangedType.Closed).Success);
            Check.False(process.HasExited);
        });
        yield return ("LegacyAction.cancel_close_wait_does_not_force_kill", CancelCloseWait);
        yield return ("LegacyAction.close_releases_handles_when_process_stays_alive", () =>
        {
            using var fixture = new OwnedProgram();
            using var process = StartOwned(fixture);
            var action = new CloseProgramAction { ProcessName = OwnedName(fixture), Force = false };
            AssertNoHandleGrowth(() =>
            {
                Check.False(action.RunAction(ApplicationChangedType.Closed).Success);
                Check.False(process.HasExited);
            });
        });
        yield return ("LegacyAction.application_start_opens_owned_shortcut", () =>
        {
            using var fixture = new OwnedProgram();
            var application = ShortcutApplication(fixture);
            try
            {
                application.StartApplication();
                using var process = fixture.WaitForProcess();
                Check.False(process.HasExited);
            }
            finally { application.Icon?.Dispose(); }
        });
        yield return ("LegacyAction.application_restart_relaunches_only_owned_fixture", () =>
        {
            using var fixture = new OwnedProgram();
            using var original = StartOwned(fixture);
            int originalId = original.Id;
            var application = ShortcutApplication(fixture);
            try
            {
                application.Restart();
                Check.True(original.WaitForExit(5000));
                using var restarted = fixture.WaitForProcess();
                Check.True(restarted.Id != originalId, "Restart must launch a new instance of the owned target.");
                Check.False(restarted.HasExited);
            }
            finally { application.Icon?.Dispose(); }
        });
    }

    private static void CancelCloseWait()
    {
        using var fixture = new OwnedProgram();
        using var process = StartOwned(fixture);
        using var stop = new CancellationTokenSource();
        using var closing = new ManualResetEventSlim();
        var action = new CloseProgramAction { ProcessName = OwnedName(fixture), Force = true };
        action.NewLog = (_, entry) =>
        {
            if (entry.Content.StartsWith("Closing ", StringComparison.Ordinal)) closing.Set();
        };
        Task<ActionEndResult> running = Task.Run(() => action.RunAction(ApplicationChangedType.Closed, stop.Token));
        try
        {
            Check.True(closing.Wait(TimeSpan.FromSeconds(5)), "The action did not enter the owned process's close wait.");
            var elapsed = Stopwatch.StartNew();
            stop.Cancel();
            bool cancelled;
            try
            {
                var result = running.GetAwaiter().GetResult();
                cancelled = !result.Success && result.ErrorObject is OperationCanceledException;
            }
            catch (OperationCanceledException) { cancelled = true; }
            Check.False(process.HasExited, "Stopping automation during its grace period must not force-kill the fixture.");
            Check.True(cancelled, "Cancellation must be observable by the action executor.");
            Check.True(elapsed.Elapsed < TimeSpan.FromSeconds(2), "Cancellation must interrupt the grace-period wait.");
        }
        finally
        {
            stop.Cancel();
            if (!process.HasExited) process.Kill();
            process.WaitForExit(5000);
            try { running.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
        }
    }

    private static string OwnedName(OwnedProgram fixture) => Path.GetFileNameWithoutExtension(fixture.FilePath);

    private static Process StartOwned(OwnedProgram fixture)
    {
        var start = new ProcessStartInfo(fixture.FilePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add("--fixture");
        start.ArgumentList.Add("wait");
        using var launcher = Process.Start(start) ?? throw new InvalidOperationException("Could not start the owned fixture.");
        return fixture.WaitForProcess();
    }

    private static ApplicationItem ShortcutApplication(OwnedProgram fixture)
    {
        string path = Path.Combine(Path.GetDirectoryName(fixture.FilePath)!, "OwnedFixture.lnk");
        Type shellType = Type.GetTypeFromProgID("WScript.Shell", true)!;
        object shell = Activator.CreateInstance(shellType)!;
        object? shortcut = null;
        try
        {
            dynamic automation = shell;
            shortcut = automation.CreateShortcut(path);
            dynamic link = shortcut;
            link.TargetPath = fixture.FilePath;
            link.Arguments = "--fixture wait";
            link.WorkingDirectory = Path.GetDirectoryName(fixture.FilePath)!;
            link.Save();
        }
        finally
        {
            if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
        }
        return new ApplicationItem("Owned regression fixture", path) { ApplicationName = OwnedName(fixture) };
    }

    private static void AssertNoHandleGrowth(Action operation)
    {
        operation();
        using var self = Process.GetCurrentProcess();
        self.Refresh();
        _ = self.HandleCount;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long budget = (Environment.Is64BitProcess ? 64L : 8L) * 1024 * 1024;
        Check.True(GC.TryStartNoGCRegion(budget), "Handle ownership test requires a short no-GC region.");
        int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
        long allocatedBefore = GC.GetTotalAllocatedBytes(true);
        int before = 0, after = 0;
        long allocated = 0;
        Exception? operationFailure = null, cleanupFailure = null;
        try
        {
            self.Refresh();
            before = self.HandleCount;
            operation();
            operation();
            self.Refresh();
            after = self.HandleCount;
        }
        catch (Exception exception) { operationFailure = exception; }
        finally
        {
            gen0 = GC.CollectionCount(0) - gen0;
            gen1 = GC.CollectionCount(1) - gen1;
            gen2 = GC.CollectionCount(2) - gen2;
            allocated = GC.GetTotalAllocatedBytes(true) - allocatedBefore;
            try
            {
                if (System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion)
                    GC.EndNoGCRegion();
            }
            catch (InvalidOperationException exception) { cleanupFailure = exception; }
        }
        if (operationFailure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(operationFailure).Throw();
        Check.True(gen0 == 0 && gen1 == 0 && gen2 == 0,
            $"Handle measurement invalidated by GC: collections={gen0},{gen1},{gen2}; allocated={allocated}; budget={budget}.");
        Check.True(after <= before, $"Process handles must be disposed before return; before={before}, after={after}.");
        if (cleanupFailure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanupFailure).Throw();
    }
}
