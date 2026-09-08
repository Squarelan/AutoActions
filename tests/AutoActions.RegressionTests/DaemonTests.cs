using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using AutoActions.Threading;

namespace AutoActions.RegressionTests;

internal static class DaemonTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Execution.monitor_callback_does_not_wait_for_profile_actions", MonitorDoesNotWait);
    }

    private static void MonitorDoesNotWait()
    {
        var application = new System.Windows.Application();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var settings = new UserAppSettings();
        Globals.Instance.Settings = settings;
        var profile = new Profile { Name = "Fixture" };
        profile.ApplicationStarted.Add(new WaitingAction(entered, release));
        settings.ApplicationProfiles.Add(profile);
        var watched = new ApplicationItem("Fixture", @"C:\__AutoActions_RegressionFixture__\game.exe");
        var assignment = ApplicationProfileAssignment.NewAssigment(watched);
        assignment.Profile = profile;
        var daemon = (AutoActionsDaemon)RuntimeHelpers.GetUninitializedObject(typeof(AutoActionsDaemon));
        Set(daemon, "_accessLock", new object());
        Set(daemon, "_lastActions", new ObservableCollection<IProfileAction>());
        var watcher = new ProcessWatcher(() => new[] { (10, "game") }, () => -1);
        watcher.AddProcess(watched);
        Set(daemon, "ApplicationWatcher", watcher);
        Type? queueType = typeof(AutoActionsDaemon).Assembly.GetType("AutoActions.ProfileActionQueue");
        IManagedThread? queue = null;
        if (queueType != null)
        {
            queue = (IManagedThread)Activator.CreateInstance(queueType, new Action<Exception>(_ => { }))!;
            Set(daemon, "_actionQueue", queue);
            queue.StartManagedThread();
        }
        MethodInfo handler = typeof(AutoActionsDaemon).GetMethod("ApplicationWatcher_ApplicationChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Task callback = Task.Run(() => handler.Invoke(daemon, [null, new ApplicationChangedEventArgs(watched, ApplicationChangedType.Started)]));
        try
        {
            Check.True(entered.Wait(TimeSpan.FromSeconds(5)), "The configured action must start.");
            Check.True(callback.Wait(TimeSpan.FromMilliseconds(500)), "The monitor callback must return while its action is still running.");
        }
        finally
        {
            release.Set();
            callback.Wait(TimeSpan.FromSeconds(5));
            queue?.StopManagedThread();
            application.Shutdown();
        }
    }

    private static void Set(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private sealed class WaitingAction(ManualResetEventSlim entered, ManualResetEventSlim release) : ProfileActionBase
    {
        public override string ActionDescription => "Waiting fixture";
        public override string ActionTypeName => "Fixture";
        public override bool CanSave => true;
        public override string CannotSaveMessage => string.Empty;
        public override ActionEndResult RunAction(ApplicationChangedType changedType)
        {
            entered.Set();
            Check.True(release.Wait(TimeSpan.FromSeconds(10)), "Fixture was not released.");
            return new ActionEndResult(true);
        }
    }
}
