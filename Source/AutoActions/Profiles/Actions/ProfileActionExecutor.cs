using CodectoryCore.Logging;
using System;
using System.Collections.Generic;
using System.Threading;

namespace AutoActions.Profiles.Actions
{
    internal static class ProfileActionExecutor
    {
        internal static ActionEndResult Run(IEnumerable<IProfileAction> actions, ApplicationChangedType changedType,
            CancellationToken token, Action<LogEntry> log, Action<IProfileAction> beforeAction = null)
        {
            var errors = new List<string>();
            foreach (var action in actions)
            {
                token.ThrowIfCancellationRequested();
                if (action == null)
                {
                    Report("Profile contains a missing action.");
                    continue;
                }
                EventHandler<LogEntry> handler = (_, entry) => log(entry);
                action.NewLog += handler;
                try
                {
                    beforeAction?.Invoke(action);
                    ActionEndResult result = action is ProfileActionBase cancellable
                        ? cancellable.RunAction(changedType, token) : action.RunAction(changedType);
                    token.ThrowIfCancellationRequested();
                    if (result == null || !result.Success)
                        Report(result?.ErrorInfo ?? (action.GetType().Name + " failed."));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception exception) { Report(exception.ToString()); }
                finally { action.NewLog -= handler; }
                if (token.WaitHandle.WaitOne(100)) token.ThrowIfCancellationRequested();
            }
            return errors.Count == 0 ? new ActionEndResult(true)
                : new ActionEndResult(false, string.Join(Environment.NewLine, errors), null);

            void Report(string message)
            {
                errors.Add(message);
                log(new LogEntry(message, LogEntryType.Error));
            }
        }
    }
}
