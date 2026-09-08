namespace AutoActions.RegressionTests;

internal static class QueueTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Execution.queue_preserves_order_without_blocking_producer", PreservesOrder);
        yield return ("Execution.queue_stop_cancels_and_discards_pending_work", StopsAndRestarts);
        yield return ("Execution.queue_continues_after_action_exception", SurvivesException);
    }

    private static void PreservesOrder()
    {
        var errors = new List<Exception>();
        var seen = new List<int>();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var queue = new ProfileActionQueue(errors.Add);
        queue.StartManagedThread();
        try
        {
            Check.True(queue.TryEnqueue(token => { entered.Set(); release.Wait(token); seen.Add(1); }));
            Check.True(entered.Wait(TimeSpan.FromSeconds(2)));
            Check.True(queue.TryEnqueue(_ => { seen.Add(2); done.Set(); }));
            Check.False(done.IsSet);
            release.Set();
            Check.True(done.Wait(TimeSpan.FromSeconds(2)));
            Check.True(seen.SequenceEqual(new[] { 1, 2 }));
            Check.Equal(0, errors.Count);
        }
        finally { release.Set(); queue.StopManagedThread(); }
    }

    private static void StopsAndRestarts()
    {
        using var entered = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        bool staleRan = false;
        var queue = new ProfileActionQueue(_ => { });
        Check.False(queue.TryEnqueue(_ => { }));
        queue.StartManagedThread();
        try
        {
            queue.TryEnqueue(token => { entered.Set(); token.WaitHandle.WaitOne(); token.ThrowIfCancellationRequested(); });
            Check.True(entered.Wait(TimeSpan.FromSeconds(2)));
            queue.TryEnqueue(_ => staleRan = true);
            queue.StopManagedThread();
            Check.False(staleRan);
            Check.False(queue.ManagedThreadIsActive);
            queue.StartManagedThread();
            Check.True(queue.TryEnqueue(_ => done.Set()));
            Check.True(done.Wait(TimeSpan.FromSeconds(2)));
        }
        finally { queue.StopManagedThread(); }
    }

    private static void SurvivesException()
    {
        var errors = new List<Exception>();
        using var done = new ManualResetEventSlim();
        var queue = new ProfileActionQueue(errors.Add);
        queue.StartManagedThread();
        try
        {
            queue.TryEnqueue(_ => throw new InvalidOperationException("fixture"));
            queue.TryEnqueue(_ => done.Set());
            Check.True(done.Wait(TimeSpan.FromSeconds(2)));
            Check.Equal(1, errors.Count);
        }
        finally { queue.StopManagedThread(); }
    }
}
