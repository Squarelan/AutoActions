// Vendored replacement for the closed-source CodectoryCore.Logging assembly.
// The original DLL uses delegate BeginInvoke internally, which was removed on
// modern .NET and crashed the process on the first logged exception. This shim
// reproduces the exact public API surface the app consumes:
//   new Logs(path, appName, version, writeEventLog)
//   Logs.Add(string, bool) / Add(LogEntry, bool) / AddException(Exception)
//   Logs.AddException(string, Exception) / LogFileEnabled / event NewLog
//   new LogEntry(string) / new LogEntry(string, LogEntryType)
//   LogEntry.Date / .EntryType / .Content   (bound in AutoActionsLogsView.xaml)
using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace CodectoryCore.Logging
{
    public enum LogEntryType
    {
        Info,
        Warning,
        Error,
        Debug
    }

    public class LogEntry
    {
        public DateTime Date { get; set; } = DateTime.Now;
        public LogEntryType EntryType { get; set; } = LogEntryType.Info;
        public string Content { get; set; }

        public LogEntry(string content) : this(content, LogEntryType.Info) { }

        public LogEntry(string content, LogEntryType entryType)
        {
            Content = content;
            EntryType = entryType;
        }
    }

    public class Logs
    {
        private static readonly object _fileLock = new object();
        private readonly string _logFilePath;
        private readonly string _appName;
        private readonly string _version;

        public bool LogFileEnabled { get; set; }

        public event EventHandler<LogEntry> NewLog;

        public Logs(string logFilePath, string appName, string version, bool writeEventLog)
        {
            _logFilePath = logFilePath;
            _appName = appName;
            _version = version;
        }

        public void Add(string message, bool writeEventLog)
            => AppendLogEntry(new LogEntry(message));

        public void Add(LogEntry entry, bool writeEventLog)
            => AppendLogEntry(entry);

        public void AddException(Exception exception)
            => AddException(exception?.Message ?? "Unknown exception", exception);

        public void AddException(string message, Exception exception)
            => AppendLogEntry(new LogEntry($"{message}\r\n{exception}", LogEntryType.Error));

        public void AppendLogEntry(LogEntry entry)
        {
            if (entry == null)
                return;

            if (LogFileEnabled && !string.IsNullOrEmpty(_logFilePath))
            {
                try
                {
                    lock (_fileLock)
                        File.AppendAllText(_logFilePath,
                            $"{entry.Date:dd.MM.yyyy HH:mm:ss.fff}\t[{entry.EntryType}]\t{entry.Content}\r\n");
                }
                catch
                {
                    // A locked/unwritable log file must never take the app down.
                }
            }

            RaiseNewLog(entry);
        }

        private void RaiseNewLog(LogEntry entry)
        {
            var handler = NewLog;
            if (handler == null)
                return;

            // The old library raised this on a threadpool thread; subscribers add
            // to UI-bound collections, so marshal to the UI dispatcher.
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
                dispatcher.BeginInvoke(new Action(() => handler.Invoke(this, entry)));
            else
                handler.Invoke(this, entry);
        }
    }
}
