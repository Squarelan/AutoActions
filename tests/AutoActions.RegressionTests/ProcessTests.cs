namespace AutoActions.RegressionTests;

internal static class ProcessTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Process.foreground_instance_wins_before_background_instance", () => AssertState(
            ApplicationState.None, [(10, "game"), (20, "game")], 10,
            ApplicationState.Focused, ApplicationChangedType.Started, ApplicationChangedType.GotFocus));
        yield return ("Process.foreground_instance_wins_after_background_instance", () => AssertState(
            ApplicationState.None, [(20, "game"), (10, "game")], 10,
            ApplicationState.Focused, ApplicationChangedType.Started, ApplicationChangedType.GotFocus));
        yield return ("Process.focused_multi_instance_does_not_repeat_events", () => AssertState(
            ApplicationState.Focused, [(10, "game"), (20, "game")], 10, ApplicationState.Focused));
        yield return ("Process.focused_multi_instance_reverse_order_does_not_lose_focus", () => AssertState(
            ApplicationState.Focused, [(20, "game"), (10, "game")], 10, ApplicationState.Focused));
        yield return ("Process.switching_instances_retains_application_focus", () => AssertState(
            ApplicationState.Focused, [(10, "game"), (20, "game")], 20, ApplicationState.Focused));
        yield return ("Process.leaving_application_reports_one_lost_focus", () => AssertState(
            ApplicationState.Focused, [(10, "game"), (20, "game")], 90,
            ApplicationState.Running, ApplicationChangedType.LostFocus));
        yield return ("Process.last_instance_closed_reports_closed", () => AssertState(
            ApplicationState.Focused, [(90, "unrelated")], 90,
            ApplicationState.None, ApplicationChangedType.Closed));
        yield return ("Process.names_are_case_insensitive", () => AssertState(
            ApplicationState.None, [(10, "GAME")], 10,
            ApplicationState.Focused, ApplicationChangedType.Started, ApplicationChangedType.GotFocus));
        yield return ("Process.unrelated_application_does_not_trigger", () => AssertState(
            ApplicationState.None, [(10, "unrelated")], 10, ApplicationState.None));
        yield return ("Process.same_name_different_path_does_not_trigger", () => AssertStateWithPaths(
            @"C:\Games\GameA\Game.exe", ApplicationState.None,
            [(10, "Game", @"D:\Games\GameB\Game.exe")], 10, ApplicationState.None));
        yield return ("Process.same_name_exact_path_matches_case_insensitively", () => AssertStateWithPaths(
            @"C:\Games\GameA\Game.exe", ApplicationState.None,
            [(10, "GAME", @"c:\games\gamea\GAME.EXE")], 10,
            ApplicationState.Focused, ApplicationChangedType.Started, ApplicationChangedType.GotFocus));
        yield return ("Process.same_name_mixed_instances_only_matches_target_path", () =>
        {
            AssertStateWithPaths(
                @"C:\Games\GameA\Game.exe", ApplicationState.None,
                [(10, "Game", @"D:\Games\GameB\Game.exe"), (20, "Game", @"C:\Games\GameA\Game.exe")], 10,
                ApplicationState.Running, ApplicationChangedType.Started);
            AssertStateWithPaths(
                @"C:\Games\GameA\Game.exe", ApplicationState.Running,
                [(10, "Game", @"D:\Games\GameB\Game.exe"), (20, "Game", @"C:\Games\GameA\Game.exe")], 20,
                ApplicationState.Focused, ApplicationChangedType.GotFocus);
        });
        yield return ("Process.unknown_path_falls_back_to_name_match", () => AssertStateWithPaths(
            @"C:\Games\GameA\Game.exe", ApplicationState.None,
            [(10, "Game", null!)], 10,
            ApplicationState.Focused, ApplicationChangedType.Started, ApplicationChangedType.GotFocus));
        yield return ("Process.uppercase_exe_extension_strips_suffix", () =>
        {
            var application = new ApplicationItem("Fixture", @"C:\Games\GameA\GAME.EXE");
            Check.Equal("GAME", application.ApplicationName);
        });
    }

    private static void AssertState(ApplicationState previous, (int Id, string Name)[] processes,
        int foreground, ApplicationState state, params ApplicationChangedType[] events)
    {
        var application = new ApplicationItem("Fixture", @"C:\__AutoActions_RegressionFixture__\game.exe");
        var result = ApplicationStateTracker.Evaluate(application, previous, processes, foreground);
        Check.Equal(state, result.State);
        Check.True(events.SequenceEqual(result.Events),
            $"Expected [{string.Join(",", events)}], received [{string.Join(",", result.Events)}].");
    }

    private static void AssertStateWithPaths(string configuredPath, ApplicationState previous,
        (int Id, string Name, string ExecutablePath)[] processes, int foreground,
        ApplicationState state, params ApplicationChangedType[] events)
    {
        var application = new ApplicationItem("Fixture", configuredPath);
        var result = ApplicationStateTracker.Evaluate(application, previous, processes, foreground);
        Check.Equal(state, result.State);
        Check.True(events.SequenceEqual(result.Events),
            $"Expected [{string.Join(",", events)}], received [{string.Join(",", result.Events)}].");
    }
}
