using AutoActions.Threading;
using AutoActions.UWP;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Management;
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
        public IReadOnlyDictionary<ApplicationItem, ApplicationState> Applications
        {
            get
            {
                lock (_applicationsLock)
                    return new ReadOnlyDictionary<ApplicationItem, ApplicationState>(_applications.ToDictionary(entry => entry.Key, entry => entry.Value));
            }
        }

        bool _stopRequested = false;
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
                List<Tuple<ApplicationItem, ApplicationChangedType>> pendingEvents = null;
                // A transient failure (e.g. a process exiting mid-enumeration, or the
                // foreground window disappearing behind the secure desktop) must never
                // escape this loop — an unhandled exception on a background thread
                // silently terminates the entire process.
                try
                {
                    lock (_applicationsLock)
                        pendingEvents = UpdateApplications();
                }
                catch (Exception ex)
                {
                    CallNewLog($"Process watcher iteration failed: {ex.Message}");
                }
                // Fire events OUTSIDE the lock: handlers run profile actions
                // synchronously (waiting for program exit, restarting apps). Holding
                // _applicationsLock during that froze AddProcess/RemoveProcess callers
                // and deadlocked with synchronous Dispatcher.Invoke on the UI thread.
                if (pendingEvents != null)
                    foreach (var pending in pendingEvents)
                        CallApplicationChanged(pending.Item1, pending.Item2);
                Thread.Sleep(Globals.GlobalRefreshInterval);
            }
        }

        private void CallApplicationChanged(ApplicationItem application, ApplicationChangedType changedType)
        {
            ApplicationChanged?.Invoke(this, new ApplicationChangedEventArgs(application,changedType));

        }
        private List<Tuple<ApplicationItem, ApplicationChangedType>> UpdateApplications()
        {
            // Caller holds _applicationsLock. Event handlers must NOT run under this
            // lock — changes are collected here and fired by the loop after release.
            List<Tuple<ApplicationItem, ApplicationChangedType>> pendingEvents = new List<Tuple<ApplicationItem, ApplicationChangedType>>();

                List<ApplicationItem> applications = _applications.Select(a => a.Key).ToList();

                Process[] processes = Process.GetProcesses();
                // Resolve the foreground process once per round and compare PIDs —
                // this avoids re-creating Process objects for every watched entry.
                int foregroundProcessId = GetForegroundProcessId();

                foreach (ApplicationItem application in applications)
                {
                    bool callNewRunning = false;
                    bool callGotFocus = false;
                    bool callLostFocus = false;
                    bool callClosed = false;
                    ApplicationState state = ApplicationState.None;
                    ApplicationState oldState = _applications[application];
                    foreach (var process in processes)
                    {
                        string processName;
                        if (process.ProcessName == "WWAHost")
                        {
                            processName = UWP.WWAHostHandler.GetProcessName(process.Id);
                        }
                        else
                            processName = process.ProcessName;
                        if (application.ApplicationName.ToUpperInvariant().Equals(processName.ToUpperInvariant())
                            || (application.IsUWP && !string.IsNullOrEmpty(application.UWPIdentity) && processName.Contains(application.UWPIdentity)))
                        {

                            state = ApplicationState.Running;

                            if (oldState == ApplicationState.None)
                                callNewRunning = true;
                            if (process.Id == foregroundProcessId)
                            {
                                state = ApplicationState.Focused;
                                if (oldState != ApplicationState.Focused)
                                    callGotFocus = true;
                            }
                            else
                            {
                                if (oldState == ApplicationState.Focused)
                                    callLostFocus = true;

                            }
                        }
                    }
                    if (state == ApplicationState.None && oldState != ApplicationState.None)
                        callClosed = true;

                    _applications[application] = state;
                    if (callNewRunning)
                        pendingEvents.Add(Tuple.Create(application, ApplicationChangedType.Started));
                    if (callGotFocus)
                        pendingEvents.Add(Tuple.Create(application, ApplicationChangedType.GotFocus));
                    if (callLostFocus)
                        pendingEvents.Add(Tuple.Create(application, ApplicationChangedType.LostFocus));
                    if (callClosed)
                        pendingEvents.Add(Tuple.Create(application, ApplicationChangedType.Closed));
                }

                // GetProcesses() hands out disposable objects; without this the
                // watcher leaked a few hundred handles per round until the GC ran.
                foreach (var process in processes)
                    process.Dispose();

            return pendingEvents;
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
                using (var hostProcess = Process.GetProcessById(processId))
                {
                    WinAPIFunctions.EnumChildWindows(hostProcess.MainWindowHandle, callback, IntPtr.Zero);
                }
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
