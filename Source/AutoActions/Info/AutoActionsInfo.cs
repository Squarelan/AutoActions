using CodectoryCore.UI.Wpf;
using AutoActions.Info.Github;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using CodectoryCore;
using AutoActions.ProjectResources;

namespace AutoActions.Info
{
    public class AutoActionsInfo : DialogViewModelBase
    {
        private GitHubData _gitHubData = null;

        private string _applicationTitle;
        public string ApplicationTitle
        {
            get { return _applicationTitle; }
            set { _applicationTitle = value; OnPropertyChanged(); OnPropertyChanged(nameof(NewUpdateAvailabe)); }
        }

        private Version _version;

        public Version Version
        {
            get { return _version; }
            set { _version = value; OnPropertyChanged(); OnPropertyChanged(nameof(NewUpdateAvailabe)); }
        }

        private Version _newestVersion;

        public Version NewestVersion
        {
            get { return _newestVersion; }
            set { _newestVersion = value; OnPropertyChanged(); OnPropertyChanged(nameof(NewUpdateAvailabe)); }
        }

        private string _changelog;

        public string ChangeLog
        {
            get { return _changelog; }
            set { _changelog = value; OnPropertyChanged(); }
        }

        private string _downloadLink;

        public string DownloadLink
        {
            get { return _downloadLink; }
            set { _downloadLink = value; OnPropertyChanged(); }
        }

        private DateTime _lastReleaseDate;

        public DateTime LastReleaseDate
        {
            get { return _lastReleaseDate; }
            set { _lastReleaseDate = value; OnPropertyChanged(); }
        }


        public bool NewUpdateAvailabe
        {
            get 
            {
                return Version != null && NewestVersion != null && Version.CompareTo(NewestVersion) < 0;
            }
        }



        private Image _logo;

        public Image Logo
        {
            get { return _logo; }
            set { _logo = value; }
        }

        public RelayCommand LoadedCommand { get; private set; }
        public RelayCommand BuyBeerCommand { get; private set; }
        public RelayCommand OpenGitHubCommand { get; private set; }

        public RelayCommand DownloadCommand { get; private set; }



        public AutoActionsInfo()
        {
            CreateRelayCommands();
            Version = VersionExtension.ApplicationVersion(System.Reflection.Assembly.GetExecutingAssembly());
            Title = ProjectLocales.Info;
        }

        private void CreateRelayCommands()
        {
            LoadedCommand = new RelayCommand(LoadingGitHubData);
            BuyBeerCommand = new RelayCommand(BuyBeer);
            OpenGitHubCommand = new RelayCommand(OpenGitHub);
            DownloadCommand = new RelayCommand(OpenDownloadLink);
        }

        public AutoActionsInfo(GitHubData gitHubData) : this()
        {
            _gitHubData = gitHubData;

        }

        private void LoadingGitHubData()
        {
            if (_gitHubData != null)
            {
                ApplyGitHubData(_gitHubData);
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    GitHubData data = GitHubIntegration.GetGitHubData();
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _gitHubData = data;
                        ApplyGitHubData(data);
                    }));
                }
                catch (Exception ex)
                {
                    Globals.Logs.AddException("Failed to fetch release information from GitHub.", ex);
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        ChangeLog = ex.Message;
                    }));
                }
            });
        }

        private void ApplyGitHubData(GitHubData data)
        {
            if (data == null)
                return;
            NewestVersion = data.CurrentVersion;
            ChangeLog = data.ChangeLog;
            LastReleaseDate = data.LastReleaseDate;
            DownloadLink = data.DownloadLink;
        }

        private void BuyBeer()
        {
            Globals.OpenExternalUrl(Application.Current?.Resources["DonateLink"] as string);
        }

        private void OpenGitHub()
        {
            Globals.OpenExternalUrl(Application.Current?.Resources["GitHubRepoLink"] as string);
        }

        private void OpenDownloadLink()
        {
            Globals.OpenExternalUrl(DownloadLink);
        }

    }
}
