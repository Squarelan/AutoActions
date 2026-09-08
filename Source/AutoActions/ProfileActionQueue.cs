using AutoActions.Threading;
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace AutoActions
{
    internal sealed class ProfileActionQueue : IManagedThread
    {
        private readonly object gate = new object();
        private readonly Action<Exception> reportError;
        private Run requested;
        private Run running;
        private Thread worker;

        public ProfileActionQueue(Action<Exception> reportError) => this.reportError = reportError;

        public bool ManagedThreadIsActive
        {
            get { lock (gate) return requested != null && !requested.Stop.IsCancellationRequested; }
        }

        public void StartManagedThread()
        {
            lock (gate)
            {
                if (ManagedThreadIsActive) return;
                if (requested != null && requested != running) requested.Dispose();
                requested = new Run();
                // A resume can wait for a non-cancellable old action without losing new work or overlapping workers.
                if (worker == null) StartWorker(requested);
            }
        }

        public bool TryEnqueue(Action<CancellationToken> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            lock (gate)
            {
                if (!ManagedThreadIsActive) return false;
                requested.Items.Add(action);
                return true;
            }
        }

        public void StopManagedThread()
        {
            Thread active;
            lock (gate)
            {
                requested?.Cancel();
                if (running != requested) running?.Cancel();
                if (requested != null && requested != running)
                {
                    requested.Dispose();
                    requested = null;
                }
                active = worker;
            }
            if (active != null && active != Thread.CurrentThread && !active.Join(TimeSpan.FromSeconds(5)))
                Report(new TimeoutException("Profile action is still stopping; a requested resume will wait for it to finish."));
        }

        private void StartWorker(Run run)
        {
            running = run;
            worker = new Thread(() => Consume(run)) { IsBackground = true, Name = "AutoActions profiles" };
            try { worker.Start(); }
            catch
            {
                worker = null;
                running = null;
                requested = null;
                run.Dispose();
                throw;
            }
        }

        private void Consume(Run run)
        {
            var token = run.Stop.Token;
            try
            {
                foreach (var action in run.Items.GetConsumingEnumerable(token))
                {
                    token.ThrowIfCancellationRequested();
                    try { action(token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                    catch (Exception exception) { Report(exception); }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                lock (gate)
                {
                    running = null;
                    worker = null;
                    if (requested == run) requested = null;
                    run.Dispose();
                    if (requested != null)
                    {
                        if (!requested.Stop.IsCancellationRequested) StartWorker(requested);
                        else { requested.Dispose(); requested = null; }
                    }
                }
            }
        }

        private void Report(Exception exception)
        {
            try { reportError?.Invoke(exception); }
            catch { /* A logging subscriber must not terminate the action worker. */ }
        }

        private sealed class Run : IDisposable
        {
            internal readonly BlockingCollection<Action<CancellationToken>> Items = new BlockingCollection<Action<CancellationToken>>();
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal void Cancel() { Stop.Cancel(); Items.CompleteAdding(); }
            public void Dispose() { Items.Dispose(); Stop.Dispose(); }
        }
    }
}
