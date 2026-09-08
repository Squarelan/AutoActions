using System.Threading;
using AutoActions.ProjectResources;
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
using System.Threading.Tasks;

namespace AutoActions.Profiles.Actions
{
    [JsonObject(MemberSerialization.OptIn)]
    public class RunProgramAction : ProfileActionBase
    {

        public override bool CanSave => !string.IsNullOrEmpty(FilePath) && File.Exists(FilePath);
        public override string CannotSaveMessage => ProjectLocales.MessageMissingFile;
        public override string ActionTypeName => ProjectResources.ProjectLocales.RunAction;


        private string _filePath = "";

        [JsonProperty]
        public string FilePath { get => _filePath; set { _filePath = value; OnPropertyChanged(); } }

        private string _arguments = "";

        [JsonProperty]
        public string Arguments { get => _arguments; set { _arguments = value; OnPropertyChanged(); } }

        private bool _waitForEnd = false;

        [JsonProperty]
        public bool WaitForEnd { get => _waitForEnd; set { _waitForEnd = value; OnPropertyChanged(); } }



        public override string ActionDescription => $"{Path.GetFileName(FilePath)} {Arguments}";

        public RelayCommand GetFileCommand { get; private set; }


        public RunProgramAction() : base()
        {
            GetFileCommand = new RelayCommand(GetFile);

        }

        public override ActionEndResult RunAction(ApplicationChangedType applicationChangedType)
            => RunAction(applicationChangedType, CancellationToken.None);

        public override ActionEndResult RunAction(ApplicationChangedType applicationChangedType, CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!File.Exists(FilePath))
                    return new ActionEndResult(false, $"File {FilePath} does not exist.", null);
                string fullPath = Path.GetFullPath(FilePath);
                string extension = Path.GetExtension(fullPath);
                using (var process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo(fullPath)
                    {
                        Arguments = Arguments ?? string.Empty,
                        WorkingDirectory = Path.GetDirectoryName(fullPath),
                        UseShellExecute = !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                            && !extension.Equals(".com", StringComparison.OrdinalIgnoreCase)
                    };
                    CallNewLog(new CodectoryCore.Logging.LogEntry($"Starting {fullPath}"));
                    if (!process.Start())
                        return new ActionEndResult(false, $"Could not start {fullPath}.", null);
                    if (WaitForEnd)
                    {
                        process.WaitForExitAsync(cancellationToken).GetAwaiter().GetResult();
                        if (process.ExitCode != 0)
                            return new ActionEndResult(false, $"{fullPath} exited with code {process.ExitCode}.", null);
                    }
                }
                return new ActionEndResult(true);
            }
            catch (Exception exception)
            {
                return new ActionEndResult(false, exception.Message, exception);
            }
        }

        public void GetFile()
        {
            OpenFileDialog fileDialog = new OpenFileDialog();
            fileDialog.DefaultExt = ".exe";
            fileDialog.Filter = "Executables (.exe)|*.exe| All Files| *.*";
            Nullable<bool> result = fileDialog.ShowDialog();
            string filePath = string.Empty;
            if (result == true)
                filePath = fileDialog.FileName;
            else
                return;
            if (!File.Exists(filePath))
                throw new Exception("Invalid file path.");
            FilePath = filePath;
        }

    }
}
