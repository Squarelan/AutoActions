using AutoActions.Info;
using AutoActions.Info.Github;
using AutoActions.Profiles;
using CodectoryCore;
using CodectoryCore.Logging;
using CodectoryCore.UI.Wpf;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace AutoActions
{
    public class Globals : BaseViewModel
    {

        public static Logs Logs = new Logs($"{System.AppDomain.CurrentDomain.BaseDirectory}AutoActions.log", "AutoActions", Assembly.GetExecutingAssembly().GetName().Version.ToString(), false);

        public static int GlobalRefreshInterval = 500;

        private string SettingsPathCompatible => $"{System.AppDomain.CurrentDomain.BaseDirectory}UserSettings.xml";

        private string SettingsPath => $"{System.AppDomain.CurrentDomain.BaseDirectory}UserSettings.json";


        public static Globals Instance = new Globals();

        private UserAppSettings _settings;
        public UserAppSettings Settings { get => _settings; set { _settings = value; OnPropertyChanged(); } }
        public bool SettingsLoadedOnce { get; private set; } = false;

        public event EventHandler SettingsLoaded;

        public bool SaveSettings(bool force = false)
        {
            if (!force && !SettingsLoadedOnce)
                return false;
            Globals.Logs.Add("Saving settings..", false);
            try
            {
                Settings.SaveSettings(SettingsPath);
                Globals.Logs.Add("Settings saved", false);
                return true;
            }
            catch (Exception ex)
            {
                Globals.Logs.AddException(ex);
                return false;
            }
        }

        public void LoadSettings()
        {
            try
            {
                Globals.Logs.Add("Loading settings...", false);
                if (File.Exists(SettingsPath))
                {
                    Settings = UserAppSettings.ReadSettings(SettingsPath);
                    SettingsLoadedOnce = true;
                }
                else if (File.Exists(SettingsPathCompatible))
                {
                    Settings = UserAppSettings.ReadSettings(SettingsPathCompatible);
                    SettingsLoadedOnce = true;
                }
                else
                {
                    Globals.Logs.Add("No settings found. Creating settings file...", false);
                    Settings = new UserAppSettings();
                    Settings.ApplicationProfiles.Add(Profile.DefaultProfile());
                    SettingsLoadedOnce = true;
                }
                FixAssignments();
                SaveSettings();
                SettingsLoaded?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                string backupFile = $"{System.AppDomain.CurrentDomain.BaseDirectory}Backup_Settings_{DateTime.Now.ToString("yyyyMMddHHmmssfff")}.json";
                if (File.Exists(SettingsPath))
                {
                    File.Move(SettingsPath, backupFile);
                    Globals.Logs.Add($"Created backup of invalid settings file: {backupFile}", false);
                    File.Delete(SettingsPath);
                }
                Globals.Logs.Add("Failed to load settings", false);
                Globals.Logs.AddException(ex);
                Settings = new UserAppSettings();
                SettingsLoadedOnce = true;
                SaveSettings(true);
                Globals.Logs.Add("Created new settings file", false);
            }
            Globals.Logs.LogFileEnabled = Settings.CreateLogFile;
            Globals.Logs.Add("Settings loaded", false);
        }

        internal void FixAssignments()
        {
            if (Settings?.ApplicationProfileAssignments == null || Settings.ApplicationProfileAssignments.Count == 0)
                return;

            var ordered = Settings.ApplicationProfileAssignments
                .Select((assignment, index) => (assignment, index))
                .OrderBy(item => item.assignment.Position < 0 ? int.MaxValue : item.assignment.Position)
                .ThenBy(item => item.index)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].assignment.Position != i)
                    ordered[i].assignment.Position = i;
            }
        }

        internal static bool OpenExternalUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)
                || !Uri.TryCreate(url, UriKind.Absolute, out Uri uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return false;

            try
            {
                using (Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }))
                    return true;
            }
            catch (Exception ex)
            {
                Logs.AddException($"Failed to open URL '{url}'.", ex);
                return false;
            }
        }



        public CheckUpdateResult CheckUpdate()
        {

            Globals.Logs.Add($"Checking for new version...", false);
            GitHubData data = null;
            try
            {
                data = GitHubIntegration.GetGitHubData();
            }
            catch (Exception ex)
            {
                Globals.Logs.AddException(ex);
                return new CheckUpdateResult(false, data);
            }
            Version localVersion = VersionExtension.ApplicationVersion(System.Reflection.Assembly.GetExecutingAssembly());
            int versionComparison = localVersion.CompareTo(data.CurrentVersion);
            if (versionComparison < 0)
            {
                Globals.Logs.Add($"Newer version availabe.", false);
                if (!Settings.AutoUpdate)
                {
                    Application.Current.Dispatcher.BeginInvoke(
                      (Action)(() =>
                      {
                          ShowInfo(data);
                      }));
                }
            }
            else
                Globals.Logs.Add($"Local version is up to date.", false);
            return new CheckUpdateResult(versionComparison < 0, data);

        }

        public void AutoUpdate(GitHubData data)
        {
            Globals.Logs.Add($"Updating AutoActions to {data.CurrentVersion}...", false);

            string applicationPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory));
            string updatePath = Path.GetFullPath(Path.Combine(applicationPath, "Update"));
            string rootPrefix = applicationPath.EndsWith(Path.DirectorySeparatorChar)
                ? applicationPath : applicationPath + Path.DirectorySeparatorChar;
            if (!updatePath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The updater directory escaped the application directory.");
            var startInfo = CreateUpdaterStartInfo(data, updatePath, applicationPath);
            if (Directory.Exists(updatePath))
            {
                if ((File.GetAttributes(updatePath) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The updater directory must not be a symbolic link.");
                Directory.Delete(updatePath, true);
            }
            DirectoryCopy(applicationPath, updatePath, true);
            using (Process process = Process.Start(startInfo))
            {
                if (process == null) throw new IOException("Could not start the updater.");
            }

            App.Current.Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown()));
        }

        internal static ProcessStartInfo CreateUpdaterStartInfo(GitHubData data, string updatePath, string applicationPath)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            string download = Environment.Is64BitProcess ? data.DirectDownload64 : data.DirectDownload86;
            if (string.IsNullOrWhiteSpace(download)) throw new ArgumentException("The update has no download URL.", nameof(data));
            using (var current = Process.GetCurrentProcess())
            {
                var info = new ProcessStartInfo(Path.Combine(updatePath, "AutoActions.Updater.exe"))
                {
                    UseShellExecute = false,
                    WorkingDirectory = updatePath
                };
                info.ArgumentList.Add("true");
                info.ArgumentList.Add(download);
                info.ArgumentList.Add(Path.TrimEndingDirectorySeparator(applicationPath));
                info.ArgumentList.Add(current.ProcessName);
                info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                info.Environment[AutoActions.Updater.UpdaterStrings.LanguageEnvironmentVariable] = System.Globalization.CultureInfo.CurrentUICulture.Name;
                return info;
            }
        }

        private static void DirectoryCopy(string sourceDirName, string destDirName, bool copySubDirs)
        {
            // Get the subdirectories for the specified directory.
            DirectoryInfo dir = new DirectoryInfo(sourceDirName);
            DirectoryInfo targetDir = new DirectoryInfo(destDirName);
            if (!dir.Exists)
            {
                throw new DirectoryNotFoundException(
                    "Source directory does not exist or could not be found: "
                    + sourceDirName);
            }
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                return;

            DirectoryInfo[] dirs = dir.GetDirectories();

            // If the destination directory doesn't exist, create it.
            Directory.CreateDirectory(destDirName);

            // Get the files in the directory and copy them to the new location.
            FileInfo[] files = dir.GetFiles();
            foreach (FileInfo file in files)
            {
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;
                if (file.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                    || file.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(file.Name, "UserSettings.json", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(file.Name, "UserSettings.xml", StringComparison.OrdinalIgnoreCase))
                    continue;
                string tempPath = Path.Combine(destDirName, file.Name);
                file.CopyTo(tempPath, true);
            }

            // If copying subdirectories, copy them and their contents to new location.
            if (copySubDirs)
            {
                foreach (DirectoryInfo subdir in dirs)
                {
                    if ((subdir.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    if (string.Equals(subdir.FullName, targetDir.FullName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    string tempPath = Path.Combine(destDirName, subdir.Name);
                    DirectoryCopy(subdir.FullName, tempPath, copySubDirs);
                }
            }
        }

        public void ShowInfo()
        {
            ShowInfo(null);
        }
        private void ShowInfo(GitHubData data)
        {
            AutoActionsInfo info;
            if (data == null)
                info = new AutoActionsInfo();
            else
                info = new AutoActionsInfo(data);
            if (DialogService != null)
                DialogService.ShowDialogModal(info, new System.Drawing.Size(600, 1000));
        }
    }
}
