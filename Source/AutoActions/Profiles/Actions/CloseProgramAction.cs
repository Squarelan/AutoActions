using AutoActions.ProjectResources;
using CodectoryCore.Logging;
using CodectoryCore.UI.Wpf;
using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AutoActions.Profiles.Actions
{
    [JsonObject(MemberSerialization.OptIn)]
    public class CloseProgramAction : ProfileActionBase
    {
        public override bool CanSave => !string.IsNullOrEmpty(ProcessName);
        public override string CannotSaveMessage => ProjectLocales.MessageMissingProcessName;
        public override string ActionTypeName => ProjectResources.ProjectLocales.CloseProgramAction;

        private string _processName = "";

        [JsonProperty]
        public string ProcessName { get => _processName; set { _processName = value; OnPropertyChanged(); } }

        private bool _force = false;

        [JsonProperty]
        public bool Force { get => _force; set { _force = value; OnPropertyChanged(); } }


        public override string ActionDescription => $"{ProjectLocales.Close} {ProcessName}";

        public RelayCommand GetFileCommand { get; private set; }


        public CloseProgramAction() : base()
        {

        }

        public override ActionEndResult RunAction(ApplicationChangedType applicationChangedType)
            => RunAction(applicationChangedType, CancellationToken.None);

        public override ActionEndResult RunAction(ApplicationChangedType applicationChangedType, CancellationToken cancellationToken)
        {
            Process[] runningProcesses = Array.Empty<Process>();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool allSucceeded = true;
                runningProcesses = Process.GetProcesses();
                bool processFound = false;
                CallNewLog(new LogEntry($"Searching for{ProcessName}..."));
                string searchName = ProcessName;
                if (searchName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    searchName = searchName.Substring(0, searchName.Length - 4);
                foreach (Process process in runningProcesses)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (string.Equals(process.ProcessName, searchName, StringComparison.OrdinalIgnoreCase))
                    {
                        processFound = true;
                        bool instanceClosed = false;
                        try
                        {
                            CallNewLog(new LogEntry($"Closing {ProcessName}..."));

                            instanceClosed = process.CloseMainWindow();
                            var wait = Stopwatch.StartNew();
                            while (!process.WaitForExit(100) && wait.ElapsedMilliseconds < 3000)
                                cancellationToken.ThrowIfCancellationRequested();
                            cancellationToken.ThrowIfCancellationRequested();
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            throw new Exception($"Closing {ProcessName} failed", ex);
                        }
                        if (!process.HasExited)
                        {
                            if (Force)
                            {
                                CallNewLog(new LogEntry($"Killing {ProcessName}..."));
                                cancellationToken.ThrowIfCancellationRequested();
                                try
                                {
                                    process.Kill();
                                    CallNewLog(new LogEntry($"Process  {ProcessName} killed.."));
                                    instanceClosed = true;

                                }
                                catch (Exception ex)
                                {
                                    throw new Exception($"Killing {ProcessName} failed", ex);
                                }
                            }
                            else
                                instanceClosed = false;
                        }
                        else
                        {
                            instanceClosed = true;
                            CallNewLog(new LogEntry($"Process  {ProcessName} closed."));
                        }

                        allSucceeded &= instanceClosed;
                    }
                }
                if (!processFound)
                    CallNewLog(new LogEntry($"Process {ProcessName} not found."));

                return new ActionEndResult(processFound && allSucceeded);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                CallNewLog(new CodectoryCore.Logging.LogEntry($"{ ex.Message }\r\n{ ex.StackTrace}", CodectoryCore.Logging.LogEntryType.Error));
                return new ActionEndResult(false, ex.Message, ex);
            }
            finally
            {
                foreach (Process process in runningProcesses)
                    process.Dispose();
            }
        }
    }
}
