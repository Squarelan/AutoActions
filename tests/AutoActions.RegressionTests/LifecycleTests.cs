using System.Reflection;

namespace AutoActions.RegressionTests;

internal static class LifecycleTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Lifecycle.self_restart_does_not_generate_another_start", SelfRestart);
        yield return ("Lifecycle.restart_failure_releases_observation_pause", RestartFailure);
        yield return ("Lifecycle.resume_replays_only_work_that_never_started", () => ResumePending(false));
        yield return ("Lifecycle.resume_discards_stale_pending_start", () => ResumePending(true));
        yield return ("Lifecycle.resume_replays_undelivered_focus_without_restarting", ResumePendingFocus);
        yield return ("Lifecycle.restart_requested_during_slow_stop_resumes_without_overlap", RestartDuringSlowStop);
    }

    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static ApplicationItem App(string name) => new(name, @"C:\__AutoActions_RegressionFixture__\" + name + ".exe");

    private static void SelfRestart()
    {
        IReadOnlyList<(int Id, string Name)> snapshot = new[] { (10, "game") };
        var watcher = new ProcessWatcher(() => snapshot, () => -1);
        var app = App("game");
        watcher.AddProcess(app);
        var seen = new List<ApplicationChangedType>();
        watcher.ApplicationChanged += (_, e) => seen.Add(e.ChangedType);
        watcher.PollOnce();
        seen.Clear();
        Restart(watcher, app, () =>
        {
            snapshot = Array.Empty<(int, string)>();
            watcher.PollOnce();
            snapshot = new[] { (20, "game") };
            watcher.PollOnce();
        });
        watcher.PollOnce();
        Check.Equal(0, seen.Count, "An intentional compatibility restart must not emit Closed/Started and restart itself again.");
    }

    private static void RestartFailure()
    {
        IReadOnlyList<(int Id, string Name)> snapshot = new[] { (10, "game") };
        var watcher = new ProcessWatcher(() => snapshot, () => -1);
        var app = App("game");
        watcher.AddProcess(app);
        watcher.PollOnce();
        try { Restart(watcher, app, () => throw new InvalidOperationException("fixture")); }
        catch (InvalidOperationException) { }
        var seen = new List<ApplicationChangedType>();
        watcher.ApplicationChanged += (_, e) => seen.Add(e.ChangedType);
        snapshot = Array.Empty<(int, string)>();
        watcher.PollOnce();
        Check.True(seen.SequenceEqual(new[] { ApplicationChangedType.Closed }));
    }

    private static void ResumePending(bool pendingAppClosed)
    {
        IReadOnlyList<(int Id, string Name)> snapshot = new[] { (10, "a") };
        var watcher = new ProcessWatcher(() => snapshot, () => -1);
        watcher.AddProcess(App("a"));
        watcher.AddProcess(App("b"));
        using var entered = new ManualResetEventSlim();
        using var bRan = new ManualResetEventSlim();
        int aCount = 0, bCount = 0;
        var queue = new ProfileActionQueue(_ => { });
        watcher.ApplicationChanged += (_, e) => queue.TryEnqueue(token =>
        {
            Delivered(watcher, e);
            if (e.Application.ApplicationName == "a")
            {
                Interlocked.Increment(ref aCount);
                entered.Set();
                token.WaitHandle.WaitOne();
                token.ThrowIfCancellationRequested();
            }
            else { Interlocked.Increment(ref bCount); bRan.Set(); }
        });
        queue.StartManagedThread();
        try
        {
            watcher.PollOnce();
            Check.True(entered.Wait(TimeSpan.FromSeconds(2)));
            snapshot = new[] { (10, "a"), (20, "b") };
            watcher.PollOnce();
            queue.StopManagedThread();
            if (pendingAppClosed) snapshot = new[] { (10, "a") };
            queue.StartManagedThread();
            watcher.StartManagedThread();
            if (!pendingAppClosed) Check.True(bRan.Wait(TimeSpan.FromSeconds(2)), "A still-running app's discarded start must be delivered after resume.");
            else Check.False(bRan.Wait(TimeSpan.FromMilliseconds(700)), "Do not replay a stale start for an app that closed during pause.");
            Check.Equal(1, aCount, "Do not rerun a start whose action already began.");
            Check.Equal(pendingAppClosed ? 0 : 1, bCount);
        }
        finally { watcher.StopManagedThread(); queue.StopManagedThread(); }
    }

    private static void ResumePendingFocus()
    {
        var watcher = new ProcessWatcher(() => new[] { (10, "game") }, () => 10);
        watcher.AddProcess(App("game"));
        using var entered = new ManualResetEventSlim();
        using var focused = new ManualResetEventSlim();
        int starts = 0;
        var queue = new ProfileActionQueue(_ => { });
        watcher.ApplicationChanged += (_, e) => queue.TryEnqueue(token =>
        {
            Delivered(watcher, e);
            if (e.ChangedType == ApplicationChangedType.Started)
            {
                Interlocked.Increment(ref starts);
                entered.Set();
                token.WaitHandle.WaitOne();
                token.ThrowIfCancellationRequested();
            }
            else if (e.ChangedType == ApplicationChangedType.GotFocus) focused.Set();
        });
        queue.StartManagedThread();
        try
        {
            watcher.PollOnce();
            Check.True(entered.Wait(TimeSpan.FromSeconds(2)));
            queue.StopManagedThread();
            queue.StartManagedThread();
            watcher.StartManagedThread();
            Check.True(focused.Wait(TimeSpan.FromSeconds(2)), "Reconcile the undelivered focus event after resume.");
            Check.Equal(1, starts);
        }
        finally { watcher.StopManagedThread(); queue.StopManagedThread(); }
    }

    private static void RestartDuringSlowStop()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var resumed = new ManualResetEventSlim();
        var queue = new ProfileActionQueue(_ => { });
        queue.StartManagedThread();
        queue.TryEnqueue(_ => { entered.Set(); release.Wait(); });
        try
        {
            Check.True(entered.Wait(TimeSpan.FromSeconds(2)));
            queue.StopManagedThread();
            queue.StartManagedThread();
            Check.True(queue.TryEnqueue(_ => resumed.Set()));
            Check.False(resumed.IsSet, "Never overlap an old action with a resumed worker.");
            release.Set();
            Check.True(resumed.Wait(TimeSpan.FromSeconds(3)), "The resume request must take effect when the old action finishes.");
        }
        finally { release.Set(); queue.StopManagedThread(); }
    }

    private static void Delivered(ProcessWatcher watcher, ApplicationChangedEventArgs e) =>
        typeof(ProcessWatcher).GetMethod("MarkEventDispatched", Hidden)?.Invoke(watcher, new object[] { e });

    private static void Restart(ProcessWatcher watcher, ApplicationItem app, Action action)
    {
        MethodInfo? method = typeof(ProcessWatcher).GetMethod("RunWithObservationPaused", Hidden);
        if (method == null) { action(); return; }
        try { method.Invoke(watcher, new object[] { app, action }); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
    }
}
