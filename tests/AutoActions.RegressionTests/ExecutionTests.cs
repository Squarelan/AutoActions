using AutoActions.Profiles.Actions;
using CodectoryCore.Logging;

namespace AutoActions.RegressionTests;

internal static class ExecutionTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Execution.reports_failed_result_and_continues", () =>
        {
            int ran = 0;
            var logs = new List<LogEntry>();
            var result = ProfileActionExecutor.Run([
                new Probe(() => new ActionEndResult(false, "expected failure", null)),
                new Probe(() => { ran++; return new ActionEndResult(true); })
            ], ApplicationChangedType.Started, CancellationToken.None, logs.Add);
            Check.False(result.Success);
            Check.Equal(1, ran);
            Check.True(logs.Count > 0, "A failed action must be observable.");
        });
        yield return ("Execution.exceptions_are_reported_and_log_handlers_detach", () =>
        {
            var action = new Probe(() => throw new InvalidOperationException("fixture"));
            var logs = new List<LogEntry>();
            var result = ProfileActionExecutor.Run([action], ApplicationChangedType.Started, CancellationToken.None, logs.Add);
            Check.False(result.Success);
            Check.True(logs.Count > 0);
            Check.True(action.NewLog == null, "A throwing action must not retain log subscribers.");
        });
        yield return ("Execution.cancelled_batch_does_not_start_actions", () =>
        {
            int ran = 0;
            using var stop = new CancellationTokenSource();
            stop.Cancel();
            Check.Throws<OperationCanceledException>(() => ProfileActionExecutor.Run([
                new Probe(() => { ran++; return new ActionEndResult(true); })
            ], ApplicationChangedType.Started, stop.Token, _ => { }));
            Check.Equal(0, ran);
        });
        yield return ("Execution.base_action_honors_preexisting_cancellation", () =>
        {
            int ran = 0;
            using var stop = new CancellationTokenSource();
            stop.Cancel();
            var action = new Probe(() => { ran++; return new ActionEndResult(true); });
            Check.Throws<OperationCanceledException>(() => action.RunAction(ApplicationChangedType.Started, stop.Token));
            Check.Equal(0, ran);
        });
        yield return ("Execution.program_wait_can_be_cancelled_without_killing_program", CancelProgramWait);
        yield return ("Execution.program_nonzero_exit_is_a_failure", ProgramNonzeroExit);
    }

    private static void CancelProgramWait()
    {
        using var fixture = new OwnedProgram();
        using var stop = new CancellationTokenSource();
        var action = new RunProgramAction { FilePath = fixture.FilePath, Arguments = "--fixture wait", WaitForEnd = true };
        Task<ActionEndResult> running = Task.Run(() => action.RunAction(ApplicationChangedType.Started, stop.Token));
        using var process = fixture.WaitForProcess();
        try
        {
            stop.Cancel();
            Check.True(SpinWait.SpinUntil(() => running.IsCompleted, TimeSpan.FromSeconds(2)), "Cancel must stop waiting, not wait for program exit.");
            var result = running.GetAwaiter().GetResult();
            Check.False(result.Success);
            Check.True(result.ErrorObject is OperationCanceledException);
            Check.False(process.HasExited, "Cancelling automation must not kill the user's program.");
        }
        finally
        {
            if (!process.HasExited) process.Kill();
            process.WaitForExit(5000);
            Check.True(SpinWait.SpinUntil(() => running.IsCompleted, TimeSpan.FromSeconds(5)));
        }
    }

    private static void ProgramNonzeroExit()
    {
        using var fixture = new OwnedProgram();
        var action = new RunProgramAction { FilePath = fixture.FilePath, Arguments = "--fixture fail", WaitForEnd = true };
        var result = action.RunAction(ApplicationChangedType.Started);
        Check.False(result.Success, "A process exiting with code 7 must not report success.");
        Check.True(!string.IsNullOrWhiteSpace(result.ErrorInfo));
    }

    private sealed class Probe(Func<ActionEndResult> run) : ProfileActionBase
    {
        public override string ActionDescription => "Regression fixture";
        public override string ActionTypeName => "Fixture";
        public override bool CanSave => true;
        public override string CannotSaveMessage => string.Empty;
        public override ActionEndResult RunAction(ApplicationChangedType changedType) => run();
    }
}
