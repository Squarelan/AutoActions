using AutoActions.Threading;
using AutoActions.UWP;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AutoActions
{
    public class ProcessWatcher : IManagedThread
    {
        public bool OneProcessIsRunning { get; private set; } = false;
        public bool OneProcessIsFocused { get; private set; } = false;

        Thread _watchProcessThread = null;

        readonly object _applicationsLock = new object();
        readonly object _accessLock = new object();

        Dictionary<ApplicationItem, ApplicationState> _applications = new Dictionary<ApplicationItem, ApplicationState>();
        private readonly Dictionary<ApplicationItem, ApplicationState> _dispatchedStates = new Dictionary<ApplicationItem, ApplicationState>();
        private readonly Dictionary<ApplicationItem, int> _pausedObservations = new Dictionary<ApplicationItem, int>(ReferenceEqualityComparer.Instance);
        public IReadOnlyDictionary<ApplicationItem, ApplicationState> Applications
        {
            get
            {
                lock (_applicationsLock)
                    return new ReadOnlyDictionary<ApplicationItem, ApplicationState>(_applications.ToDictionary(entry => entry.Key, entry => entry.Value));
            }
        }

        private readonly Func<IReadOnlyList<(int Id, string Name, string ExecutablePath)>> _readProcesses;
        private readonly Func<int> _readForeground;

        volatile bool _stopRequested = false;
        bool _isRunning = false;
        // Generation token: incremented on every start. The loop captures its own
        // generation, so an abandoned watcher (stop timed out while stuck inside a
        // slow profile action) exits as soon as a newer watcher has started — this
        // keeps the "at most one watcher" invariant without blocking forever.
        private volatile int _generation = 0;
        public bool IsRunning { get => _isRunning; private set => _isRunning = value; }

        public bool ManagedThreadIsActive => IsRunning;

        public event EventHandler<string> NewLog;
        //public event EventHandler OneProcessIsRunningChanged;
        //public event EventHandler FocusedProcessChanged;
        public event EventHandler<ApplicationChangedEventArgs> ApplicationChanged;


        public ProcessWatcher()
        {
            _readProcesses = ReadProcesses;
            _readForeground = GetForegroundProcessId;
        }

        internal ProcessWatcher(Func<IReadOnlyList<(int Id, string Name)>> readProcesses, Func<int> readForeground)
        {
            if (readProcesses == null) throw new ArgumentNullException(nameof(readProcesses));
            _readProcesses = () =>
            {
                var list = readProcesses();
                var expanded = new (int Id, string Name, string ExecutablePath)[list.Count];
                for (int i = 0; i < list.Count; i++)
                    expanded[i] = (list[i].Id, list[i].Name, null);
                return expanded;
            };
            _readForeground = readForeground ?? throw new ArgumentNullException(nameof(readForeground));
        }

        internal ProcessWatcher(Func<IReadOnlyList<(int Id, string Name, string ExecutablePath)>> readProcesses, Func<int> readForeground)
        {
            _readProcesses = readProcesses ?? throw new ArgumentNullException(nameof(readProcesses));
            _readForeground = readForeground ?? throw new ArgumentNullException(nameof(readForeground));
        }

        private void CallNewLog(string logMessage)
        {
            NewLog?.Invoke(this, logMessage);
        }
  
        public void AddProcess(ApplicationItem application)
        {
            lock (_applicationsLock)
            {
                if (!_applications.ContainsKey(application))
                {
                    _applications.Add(application, ApplicationState.None);
                    _dispatchedStates[application] = ApplicationState.None;
                    CallNewLog($"Application added to process watcher: {application}");
                }
            }
        }

        public void RemoveProcess(ApplicationItem application)
        {
            lock (_applicationsLock)
            {
                if (_applications.ContainsKey(application))
                {
                    _applications.Remove(application);
                    _dispatchedStates.Remove(application);
                    CallNewLog($"Application removed process watcher: {application}");
                }
            }
        }


        public void StartManagedThread()
        {
            lock (_accessLock)
            {
                if (IsRunning)
                    return;
                CallNewLog($"Starting process watcher...");
                _stopRequested = false;
                lock (_applicationsLock)
                    foreach (var application in _applications.Keys.ToList())
                        _applications[application] = _dispatchedStates[application];
                int generation = ++_generation;
                _isRunning = true;
                _watchProcessThread = new Thread(WatchProcessLoop);
                _watchProcessThread.IsBackground = true;
                _watchProcessThread.Start(generation);
                CallNewLog($"Process watcher started");
            }
        }

        public void StopManagedThread()
        {
            lock (_accessLock)
            {
                if (!IsRunning)
                    return;
                CallNewLog($"Stopping process watcher...");
                _stopRequested = true;
                if (_watchProcessThread != null && !_watchProcessThread.Join(TimeSpan.FromSeconds(10)))
                    CallNewLog("Process watcher thread did not stop within 10s; it will exit after finishing its current action.");
                _isRunning = false;
                _watchProcessThread = null;
                CallNewLog($"Process watcher stopped.");
            }
        }

        private void WatchProcessLoop(object state)
        {
            int generation = (int)state;
            while (!_stopRequested && generation == _generation)
            {
                try { PollOnce(); }
                catch (Exception exception) { CallNewLog($"Process watcher iteration failed: {exception.Message}"); }
                Thread.Sleep(Globals.GlobalRefreshInterval);
            }
        }

        private void CallApplicationChanged(ApplicationItem application, ApplicationChangedType changedType)
        {
            ApplicationChanged?.Invoke(this, new ApplicationChangedEventArgs(application,changedType));

        }
        internal bool MarkEventDispatched(ApplicationChangedEventArgs change)
        {
            lock (_applicationsLock)
            {
                if (!_applications.ContainsKey(change.Application)) return false;
                switch (change.ChangedType)
                {
                    case ApplicationChangedType.Started:
                    case ApplicationChangedType.LostFocus:
                        _dispatchedStates[change.Application] = ApplicationState.Running;
                        break;
                    case ApplicationChangedType.GotFocus:
                        _dispatchedStates[change.Application] = ApplicationState.Focused;
                        break;
                    case ApplicationChangedType.Closed:
                        _dispatchedStates[change.Application] = ApplicationState.None;
                        break;
                    default: return false;
                }
                return true;
            }
        }

        internal bool RunWithObservationPaused(ApplicationItem application, Action action)
        {
            lock (_applicationsLock)
            {
                if (!_applications.TryGetValue(application, out var state) || state == ApplicationState.None) return false;
                _pausedObservations.TryGetValue(application, out int count);
                _pausedObservations[application] = count + 1;
            }
            try { action(); return true; }
            finally
            {
                lock (_applicationsLock)
                {
                    int count = _pausedObservations[application];
                    if (count == 1) _pausedObservations.Remove(application);
                    else _pausedObservations[application] = count - 1;
                }
            }
        }

        internal void PollOnce()
        {
            List<Tuple<ApplicationItem, ApplicationChangedType>> pendingEvents;
            lock (_applicationsLock) pendingEvents = UpdateApplications();
            foreach (var pending in pendingEvents) CallApplicationChanged(pending.Item1, pending.Item2);
        }

        private List<Tuple<ApplicationItem, ApplicationChangedType>> UpdateApplications()
        {
            var pendingEvents = new List<Tuple<ApplicationItem, ApplicationChangedType>>();
            var snapshot = _readProcesses();
            int foreground = _readForeground();
            foreach (var application in _applications.Keys.ToList())
            {
                if (_pausedObservations.ContainsKey(application)) continue;
                var result = ApplicationStateTracker.Evaluate(application, _applications[application], snapshot, foreground);
                _applications[application] = result.State;
                foreach (var changed in result.Events) pendingEvents.Add(Tuple.Create(application, changed));
            }
            return pendingEvents;
        }

        private IReadOnlyList<(int Id, string Name, string ExecutablePath)> ReadProcesses()
        {
            var watchedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool watchUwp = false;
            foreach (var app in _applications.Keys)
            {
                if (!string.IsNullOrEmpty(app.ApplicationName))
                    watchedNames.Add(app.ApplicationName);
                if (app.IsUWP)
                    watchUwp = true;
            }

            var snapshot = new List<(int Id, string Name, string ExecutablePath)>();
            Process[] processes = Process.GetProcesses();
            try
            {
                foreach (var process in processes)
                {
                    string name = process.ProcessName;
                    string executablePath = null;
                    if (watchUwp && string.Equals(name, "WWAHost", StringComparison.OrdinalIgnoreCase))
                        name = WWAHostHandler.GetProcessName(process.Id);
                    else if (watchedNames.Contains(name))
                        executablePath = WinAPIFunctions.GetProcessImagePath(process.Id);
                    snapshot.Add((process.Id, name, executablePath));
                }
                return snapshot;
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }

        /// <summary>
        /// Returns the process ID of the foreground application, resolving UWP apps
        /// hosted by ApplicationFrameHost to their real child process. Returns -1
        /// when there is no usable foreground window (secure desktop on lock
        /// screen/UAC, transient states while windows switch, or the process dying
        /// mid-lookup) — callers treat -1 as "nothing focused".
        /// </summary>
        private int GetForegroundProcessId()
        {
            try
            {
                IntPtr foregroundWindow = WinAPIFunctions.GetforegroundWindow();
                if (foregroundWindow == IntPtr.Zero)
                    return -1;

                int processId = WinAPIFunctions.GetWindowProcessId(foregroundWindow);
                if (GetProcessNameById(processId) != "ApplicationFrameHost")
                    return processId;

                int realProcessId = -1;
                WinAPIFunctions.WindowEnumProc callback = (hwnd, lparam) =>
                {
                    int childProcessId = WinAPIFunctions.GetWindowProcessId(hwnd);
                    if (childProcessId > 0 && GetProcessNameById(childProcessId) != "ApplicationFrameHost")
                    {
                        realProcessId = childProcessId;
                        return false; // first non-host child is the real UWP process
                    }
                    return true;
                };
                WinAPIFunctions.EnumChildWindows(foregroundWindow, callback, IntPtr.Zero);
                return realProcessId != -1 ? realProcessId : processId;
            }
            catch (Exception)
            {
                // The foreground process can exit between window lookup and here;
                // report "nothing focused" for this round instead of crashing.
                return -1;
            }
        }

        private static string GetProcessNameById(int processId)
        {
            if (processId <= 0)
                return string.Empty;
            try
            {
                using (var process = Process.GetProcessById(processId))
                    return process.ProcessName;
            }
            catch (ArgumentException)
            {
                // Process already exited.
                return string.Empty;
            }
        }


    }
}
