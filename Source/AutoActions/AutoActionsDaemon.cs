using AutoActions.Audio;
using AutoActions.Displays;
using AutoActions.Info;
using AutoActions.Info.Github;
using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using AutoActions.ProjectResources;
using AutoActions.Threading;
using CodectoryCore;
using CodectoryCore.Logging;
using CodectoryCore.UI.Wpf;
using CodectoryCore.Windows;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace AutoActions
{
    public class AutoActionsDaemon : BaseViewModel
    {

        readonly object _accessLock = new object();
        readonly object _lifecycleLock = new object();
        private ProfileActionQueue _actionQueue;
        private bool _showView = false;
        private ApplicationItem _currentApplication = null;
        private Profile _currentProfile = null;
        private ObservableCollection<IProfileAction> _lastActions;


        private bool _hdrIsActive;


        private bool started = false;
        public bool Started { get => started; private set { started = value; OnPropertyChanged(); } }
        ThreadManager _threadManager;
        ProcessWatcher ApplicationWatcher;
        TrayMenuHelper TrayMenuHelper;

        LogsStorage _logsStorage;


        #region RelayCommands

        public RelayCommand ActivateHDRCommand { get; private set; }
        public RelayCommand DeactivateHDRCommand { get; private set; }
        public RelayCommand AddAssignmentCommand { get; private set; }
        public RelayCommand<ApplicationProfileAssignment> EditApplicationCommand { get; private set; }

        public RelayCommand<ApplicationProfileAssignment> RemoveAssignmentCommand { get; private set; }

        public RelayCommand<ApplicationProfileAssignment> MoveAssignmentUpCommand { get; private set; }
        public RelayCommand<ApplicationProfileAssignment> MoveAssignmentDownCommand { get; private set; }

        public RelayCommand AddProfileCommand { get; private set; }
        public RelayCommand<Profile> RemoveProfileCommand { get; private set; }
        public RelayCommand ShowInfoCommand { get; private set; }
        public RelayCommand ShowLogsCommand { get; private set; }
        public RelayCommand ShowLicenseCommand { get; private set; }

        public RelayCommand LoadingCommand { get; private set; }
        public RelayCommand ClosingCommand { get; private set; }
        public RelayCommand ShutdownCommand { get; private set; }
        public RelayCommand BuyBeerCommand { get; private set; }

        public RelayCommand<ApplicationProfileAssignment> StartApplicationCommand { get; private set; }

        #endregion RelayCommands

        public UserAppSettings Settings { get => Globals.Instance.Settings; set { Globals.Instance.Settings = value; OnPropertyChanged(); } }
        public Profile CurrentProfile { get => _currentProfile; set { _currentProfile = value; OnPropertyChanged(); } }
        public ObservableCollection<IProfileAction> LastActions { get => _lastActions; set { _lastActions = value; OnPropertyChanged(); } }



        public bool Initialized { get; private set; } = false;
        public bool ShowView { get => _showView; set { _showView = value; OnPropertyChanged(); } } 

        public ApplicationItem CurrentApplication { get => _currentApplication; set { _currentApplication = value; OnPropertyChanged(); } }

        public bool HDRIsActive { get => _hdrIsActive; set { _hdrIsActive = value; OnPropertyChanged(); } }
        public Version Version
        {
            get
            {
                return VersionExtension.ApplicationVersion(System.Reflection.Assembly.GetExecutingAssembly());
            }
        }


        public AutoActionsDaemon()
        {
            //ChangeLanguage( new System.Globalization.CultureInfo("en-US"));
            CodectoryCore.UI.Wpf.SplashScreen splashScreen = new CodectoryCore.UI.Wpf.SplashScreen();

            splashScreen.SetImageFromBitmap(ProjectLocales.SplashScreen);
            if (!Settings.HideSplashScreenOnStartup)
            {
                splashScreen.Show();
                System.Threading.Thread.Sleep(1000);
            }
            try
            {
                Initialize();

            }
            finally
            {
                splashScreen.Close();
            }
        }

        private void ChangeLanguage(CultureInfo culture)
        {
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.CreateSpecificCulture(culture.Name);
            Thread.CurrentThread.CurrentUICulture = CultureInfo.CreateSpecificCulture(culture.Name);
        }

        #region Initialization

        private void Initialize()
        {

            lock (_accessLock)
            {

                try
                {
                    if (Initialized)
                        return;
                    _threadManager = new ThreadManager();
                    _threadManager.NewLog += (o, e) => Globals.Logs.Add(e, false);
                    _logsStorage = new LogsStorage();
                    _lastActions = new ObservableCollection<IProfileAction>();
                    InitializeApplicationWatcher();
                    InitializeSettings();
              
                    Globals.Logs.Add("Initializing...", false);
                    Task.Run(() =>
                    {
                        if (!Settings.CheckForNewVersion)
                            return;

                        CodectoryCore.UI.Wpf.SplashScreen updateScreen = null;
                        try
                        {
                            CheckUpdateResult result = Globals.Instance.CheckUpdate();
                            if (result.UpdateAvailable && Settings.AutoUpdate)
                            {
                                if (!Settings.HideSplashScreenOnAutoUpdate)
                                {
                                    Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                                    {
                                        updateScreen = new CodectoryCore.UI.Wpf.SplashScreen();
                                        updateScreen.SetImageFromBitmap(ProjectLocales.SplashScreen);
                                        updateScreen.Text = ProjectLocales.Updating;
                                        updateScreen.Show();
                                    }));
                                    System.Threading.Thread.Sleep(1000);
                                }

                                Globals.Instance.AutoUpdate(result.GitHubData);
                            }
                        }
                        catch (Exception ex)
                        {
                            Globals.Logs.AddException("Auto-update check/launch failed.", ex);
                            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                try { updateScreen?.Close(); }
                                catch { }
                            }));
                        }
                    });
            
                    InitializeDisplayManager();
                    InitializeAudioManager();
                    InitializeTrayMenuHelper();
                    Globals.Instance.SaveSettings();
                    CreateRelayCommands();
                    ShowView = !Settings.StartMinimizedToTray;
                    Initialized = true;
                    Globals.Logs.Add("Initialized", false);
                    Start();

                }
                catch (Exception ex)
                {
                    Globals.Logs.AddException(ex);
                    throw;
                }
    
            }
        }

        private void InitializeApplicationWatcher()
        {
            _actionQueue = new ProfileActionQueue(exception => Globals.Logs.AddException(exception));
            _threadManager.Add(_actionQueue);
            ApplicationWatcher = new ProcessWatcher();
            ApplicationWatcher.NewLog += ApplicationWatcher_NewLog;
            ApplicationWatcher.ApplicationChanged += ApplicationWatcher_ApplicationChanged;
            _threadManager.Add(ApplicationWatcher);
        }

        private void ApplicationWatcher_ApplicationChanged(object sender, ApplicationChangedEventArgs e)
        {
            _actionQueue.TryEnqueue(token =>
            {
                token.ThrowIfCancellationRequested();
                if (!ApplicationWatcher.MarkEventDispatched(e)) return;
                Globals.Logs.Add($"Application {e.Application} changed: {e.ChangedType}", false);
                CurrentApplication = e.Application;
                UpdateCurrentProfile(e.Application, e.ChangedType, token);
                if (e.ChangedType == ApplicationChangedType.Closed) CurrentApplication = null;
            });
        }

        private void ApplicationWatcher_NewLog(object sender, string e)
        {
            Globals.Logs.Add(e, false);
        }

        private void UpdateCurrentProfile(ApplicationItem application, ApplicationChangedType changedType, CancellationToken token)
        {
            ApplicationProfileAssignment assignment;
            Profile profile;
            List<IProfileAction> actions;
            lock (_accessLock)
            {
                assignment = Settings.ApplicationProfileAssignments.FirstOrDefault(
                    item => string.Equals(item.Application?.ApplicationFilePath, application.ApplicationFilePath, StringComparison.OrdinalIgnoreCase));
                profile = assignment?.Profile;
                if (profile == null)
                {
                    CurrentProfile = null;
                    return;
                }
                bool profileChanged = !Equals(profile, CurrentProfile);
                CurrentProfile = profile;
                if (profileChanged) Globals.Logs.Add($"Profile changed to {profile.Name}", false);
                switch (changedType)
                {
                    case ApplicationChangedType.Started: actions = profile.ApplicationStarted.ToList(); break;
                    case ApplicationChangedType.Closed: actions = profile.ApplicationClosed.ToList(); break;
                    case ApplicationChangedType.GotFocus: actions = profile.ApplicationGotFocus.ToList(); break;
                    case ApplicationChangedType.LostFocus: actions = profile.ApplicationLostFocus.ToList(); break;
                    default: return;
                }
            }
            if (actions.Count > 0)
                App.Current?.Dispatcher.BeginInvoke(new Action(() => LastActions.Clear()));
            ActionEndResult result = ProfileActionExecutor.Run(actions, changedType, token, Globals.Logs.AppendLogEntry,
                action => { App.Current?.Dispatcher.BeginInvoke(new Action(() => LastActions.Add(action))); });
            token.ThrowIfCancellationRequested();
            if (result.Success && profile.RestartApplication && changedType == ApplicationChangedType.Started)
                ApplicationWatcher.RunWithObservationPaused(application, () => assignment.Application.Restart());
            if (changedType == ApplicationChangedType.Closed) CurrentProfile = null;
        }

        private void ActionLog(object sender, LogEntry entry)
        {
            Globals.Logs.AppendLogEntry(entry);
        }


        private void InitializeTrayMenuHelper()
        {
            Globals.Logs.Add("Initializing TrayMenu...", false);
            TrayMenuHelper = new TrayMenuHelper();
            TrayMenuHelper.Initialize();
            TrayMenuHelper.OpenViewRequested += TrayMenuHelper_OpenViewRequested;
            TrayMenuHelper.CloseApplicationRequested += TrayMenuHelper_CloseApplicationRequested;
            //TrayMenuHelper.SwitchTrayIcon(Settings.StartMinimizedToTray);
        }

        private void InitializeDisplayManager()
        {
            Globals.Logs.Add("Initializing DisplayManager...", false);
            DisplayManagerHandler.Instance.LoadKnownDisplays(Settings.Displays.ToList());
            DisplayManagerHandler.Instance.HDRIsActiveChanged += MonitorManager_HDRIsActiveChanged;
            DisplayManagerHandler.Instance.ExceptionThrown += (o, ex) => Globals.Logs.AddException(ex);
            DisplayManagerHandler.Instance.SelectedHDR = !Settings.GlobalAutoActions;
            HDRIsActive = DisplayManagerHandler.Instance.GlobalHDRIsActive;
        }


        private void InitializeAudioManager()
        {
            Globals.Logs.Add("Initializing AudioManager...", false);
            AudioController.Instance.UpdateDevices();
        }

        private void CreateRelayCommands()
        {
            ActivateHDRCommand = new RelayCommand(DisplayManagerHandler.Instance.ActivateHDR);
            DeactivateHDRCommand = new RelayCommand(DisplayManagerHandler.Instance.DeactivateHDR);
            AddAssignmentCommand = new RelayCommand(AddAssignment);
            EditApplicationCommand = new RelayCommand<ApplicationProfileAssignment>(EditApplication);
            RemoveAssignmentCommand = new RelayCommand<ApplicationProfileAssignment>(RemoveAssignment);

            MoveAssignmentUpCommand = new RelayCommand<ApplicationProfileAssignment>(MoveAssignmentUp);
            MoveAssignmentDownCommand = new RelayCommand<ApplicationProfileAssignment>(MoveAssignmentDown);

            AddProfileCommand = new RelayCommand(AddProfile);
            RemoveProfileCommand = new RelayCommand<Profile>(RemoveProfile);


            ClosingCommand = new RelayCommand(Closing);
            ShutdownCommand = new RelayCommand(Shutdown);
            StartApplicationCommand = new RelayCommand<ApplicationProfileAssignment>(LaunchApplication);
            ShowLicenseCommand = new RelayCommand(ShowLicense);
            ShowInfoCommand = new RelayCommand(Globals.Instance.ShowInfo);
            ShowLogsCommand = new RelayCommand(ShowLogs);

            BuyBeerCommand = new RelayCommand(BuyBeer);
        }







        #endregion Initialization


        private void MonitorManager_HDRIsActiveChanged(object sender, EventArgs e)
        {
            HDRIsActive = DisplayManagerHandler.Instance.GlobalHDRIsActive;
        }


        private void TrayMenuHelper_OpenViewRequested(object sender, EventArgs e)
        {
            ShowView = true;
        }

        private void TrayMenuHelper_CloseApplicationRequested(object sender, EventArgs e)
        {
            Shutdown();
        }

        private void InitializeSettings()
        {
            Settings.ApplicationProfileAssignments.Sort(a => a.Position, ListSortDirection.Ascending);
            Settings.ApplicationProfileAssignments.CollectionChanged += ApplicationProfileAssigments_CollectionChanged;
            Settings.ApplicationProfiles.CollectionChanged += ApplicationProfiles_CollectionChanged;
            Settings.ActionShortcuts.CollectionChanged += ActionShortcuts_CollectionChanged;
            Settings.Displays.CollectionChanged += Monitors_CollectionChanged;



            Settings.PropertyChanged += Settings_PropertyChanged;

            ApplicationProfileAssigments_CollectionChanged(Settings.ApplicationProfileAssignments, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, Settings.ApplicationProfileAssignments.ToList()));
            ApplicationProfiles_CollectionChanged(Settings.ApplicationProfiles, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, Settings.ApplicationProfiles.ToList()));
            ActionShortcuts_CollectionChanged(Settings.ActionShortcuts, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, Settings.ActionShortcuts.ToList()));
            Monitors_CollectionChanged(Settings.Displays, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, Settings.Displays.ToList()));


            Globals.Logs.LogFileEnabled = Settings.CreateLogFile;
            Globals.Logs.Add("Iniialized settings", false);
        }




        private void TrayMenu_TrayLeftMouseDown(object sender, RoutedEventArgs e)
        {
            Globals.Logs.Add("Open app from Tray", false);
            ShowView = true;

        }


        private void LaunchApplication(ApplicationProfileAssignment assingment)
        {
            if (assingment?.Application == null)
                return;
            var app = assingment.Application;
            Globals.Logs.Add($"Start application {app.ApplicationName}", false);
            Task.Run(() =>
            {
                try
                {
                    app.StartApplication();
                }
                catch (Exception ex)
                {
                    Globals.Logs.AddException(ex);
                }
            });
        }

        private void Closing()
        {
            if (Settings.CloseToTray)
            {
                Globals.Logs.Add($"Minimizing to tray...", false);
            }
            else
            {
                TrayMenuHelper?.SwitchTrayIcon(false);

                Globals.Logs.Add($"Shutting down...", false);
                Shutdown();
            }
        }

        private void Shutdown()
        { 
            Settings.Displays = DisplayManagerHandler.Instance?.Displays;
            Globals.Logs.Add($"Stopping application watcher...", false);
            Stop();
            try
            {
                TrayMenuHelper?.Dispose();
            }
            catch { }
            Application.Current.Shutdown();
        }

 
        public void Start()
        {
            lock (_lifecycleLock)
            {
                if (Started)
                    return;
                Globals.Logs.Add($"Start threads..", false);
                _threadManager.StartThreads();
                Globals.Logs.Add($"Threads started", false);
                Started = true;
                // UpdateHDRModeBasedOnCurrentApplication();
            }
        }

        public void Stop()
        {
            lock (_lifecycleLock)
            {
                if (!Started)
                    return;
                Globals.Logs.Add($"Stopping threads...", false);
                _threadManager.StopThreads();
                Globals.Logs.Add($"Threads stopped", false);
                Started = false;
            }

        }


        #region Process handling


        private void AddAssignment()
        {
            ApplicationAdder adder = new ApplicationAdder();
            adder.DialogService = DialogService;
            adder.OKClicked += (o, e) =>
            {
                lock (_accessLock)
                {
                    if (!Settings.ApplicationProfileAssignments.Any(pi =>
                        string.Equals(pi.Application?.ApplicationFilePath, adder.ApplicationItem?.ApplicationFilePath, StringComparison.OrdinalIgnoreCase)))
                    {
                        var assignment = ApplicationProfileAssignment.NewAssigment(adder.ApplicationItem);
                        if (Settings.DefaultProfile != null)
                            assignment.Profile = Settings.DefaultProfile;
                    }
                    Settings.ApplicationProfileAssignments.Sort(x => x.Position, System.ComponentModel.ListSortDirection.Ascending);
                }
            };
            if (DialogService != null)
                DialogService.ShowDialogModal(adder, new System.Drawing.Size(800, 600));
        }


        private void EditApplication(ApplicationProfileAssignment assignment)
        {
            if (assignment == null)
                return;

            ApplicationAdder adder = new ApplicationAdder(assignment.Application);
            adder.DialogService = DialogService;
            adder.OKClicked += (o, e) =>
            {
                lock (_accessLock)
                {
                    var oldApp = assignment.Application;
                    var newApp = adder.ApplicationItem;
                    assignment.Application = newApp;
                    if (!ReferenceEquals(oldApp, newApp))
                    {
                        if (oldApp != null)
                        {
                            ApplicationWatcher?.RemoveProcess(oldApp);
                            oldApp.PropertyChanged -= SaveSettingsOnPropertyChanged;
                        }
                        if (newApp != null)
                        {
                            ApplicationWatcher?.AddProcess(newApp);
                            newApp.PropertyChanged += SaveSettingsOnPropertyChanged;
                        }
                    }
                }
            };
            if (DialogService != null)
                DialogService.ShowDialogModal(adder, new System.Drawing.Size(800, 600));
        }

        private void RemoveAssignment(ApplicationProfileAssignment assignment)
        {
            lock (_accessLock)
            {
                Settings.ApplicationProfileAssignments.Remove(assignment);
                Settings.ApplicationProfileAssignments.Sort(x => x.Position, System.ComponentModel.ListSortDirection.Ascending);
            }
        }

        private void MoveAssignmentDown(ApplicationProfileAssignment assignment)
        {
            lock (_accessLock)
            {
                if (assignment == null || assignment.Position >= Settings.ApplicationProfileAssignments.Count - 1)
                    return;
                Settings.ApplicationProfileAssignments.Move(assignment.Position, assignment.Position + 1);
            }
        }

        private void MoveAssignmentUp(ApplicationProfileAssignment assignment)
        {
            lock (_accessLock)
            {
                if (assignment == null || assignment.Position <= 0)
                    return;
                Settings.ApplicationProfileAssignments.Move(assignment.Position, assignment.Position - 1);
            }
        }

        private void AddProfile()
        {
            lock (_accessLock)
            {
                int count = 0;
                string profileName = string.Empty;
                while (string.IsNullOrEmpty(profileName) || Settings.ApplicationProfiles.Any(p => p.Name.ToUpperInvariant().Equals(profileName.ToUpperInvariant())))
                {
                    count++;
                    profileName = $"{ProjectLocales.Profile} {count}";
                }
                Settings.ApplicationProfiles.Add(new Profile() { Name = profileName });
            }
        }


        private void RemoveProfile(Profile profile)
        {
            lock (_accessLock)
            {
                Settings.ApplicationProfiles.Remove(profile);
            }
        }

        #endregion Process handling 


        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            lock (_accessLock)
            {
                try
                {
                    if (string.Equals(e.PropertyName, nameof(Settings.AutoStart), StringComparison.Ordinal))
                    {
                        string executablePath = Environment.ProcessPath ?? System.Reflection.Assembly.GetEntryAssembly()?.Location;
                        if (!string.IsNullOrEmpty(executablePath))
                        {
                            if (Settings.AutoStart)
                                AutoStart.Activate(ProjectLocales.AutoActions, executablePath);
                            else
                                AutoStart.Deactivate(ProjectLocales.AutoActions, executablePath);
                        }
                    }
                    else if (string.Equals(e.PropertyName, nameof(Settings.GlobalAutoActions), StringComparison.Ordinal))
                    {
                        DisplayManagerHandler.Instance.SelectedHDR = !Settings.GlobalAutoActions;
                    }
                }
                catch (Exception ex)
                {
                    Globals.Logs.AddException(ex);
                }
                Globals.Logs.LogFileEnabled = Settings.CreateLogFile;
                Globals.Instance.SaveSettings();
            }
        }


        private void Monitors_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {

            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:

                    foreach (Display display in e.NewItems)
                    {
                        Globals.Logs.Add($"Display added: {display.Name}", false);
                        display.PropertyChanged += Monitor_PropertyChanged;
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (Display display in e.OldItems)
                    {
                        Globals.Logs.Add($"Display removed: {display.Name}", false);
                        display.PropertyChanged -= Monitor_PropertyChanged;
                    }
                    break;
            }

            Globals.Instance.SaveSettings();
        }

        private void Monitor_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Display.Managed))
                Globals.Instance.SaveSettings();
        }
        private void ApplicationProfiles_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {

            switch (e.Action)
            {

                case NotifyCollectionChangedAction.Add:
                    foreach (Profile profile in e.NewItems)
                    {
                        Globals.Logs.Add($"Profile added: {profile.Name}", false);
                        profile.ApplicationClosed.CollectionChanged += ProfileActions_CollectionChanged;
                        profile.ApplicationStarted.CollectionChanged += ProfileActions_CollectionChanged;
                        profile.ApplicationLostFocus.CollectionChanged += ProfileActions_CollectionChanged;
                        profile.ApplicationGotFocus.CollectionChanged += ProfileActions_CollectionChanged;
                        ProfileActions_CollectionChanged(profile.ApplicationClosed, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, profile.ApplicationClosed.ToList()));
                        ProfileActions_CollectionChanged(profile.ApplicationStarted, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, profile.ApplicationStarted.ToList()));
                        ProfileActions_CollectionChanged(profile.ApplicationLostFocus, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, profile.ApplicationLostFocus.ToList()));
                        ProfileActions_CollectionChanged(profile.ApplicationGotFocus, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, profile.ApplicationGotFocus.ToList()));
                        profile.PropertyChanged += SaveSettingsOnPropertyChanged;
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (Profile profile in e.OldItems)
                    {
                        Globals.Logs.Add($"Profile removed: {profile.Name}", false);
                        profile.ApplicationClosed.CollectionChanged -= ProfileActions_CollectionChanged;
                        profile.ApplicationStarted.CollectionChanged -= ProfileActions_CollectionChanged;
                        profile.ApplicationLostFocus.CollectionChanged -= ProfileActions_CollectionChanged;
                        profile.ApplicationGotFocus.CollectionChanged -= ProfileActions_CollectionChanged;
                        foreach (IProfileAction action in profile.ApplicationClosed.Concat(profile.ApplicationStarted)
                            .Concat(profile.ApplicationLostFocus).Concat(profile.ApplicationGotFocus))
                        {
                            if (action is BaseViewModel vm)
                                vm.PropertyChanged -= SaveSettingsOnPropertyChanged;
                        }
                        profile.PropertyChanged -= SaveSettingsOnPropertyChanged;
                    }
                    break;
            }
            Globals.Instance.SaveSettings();

        }

        private void ActionShortcuts_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {

                case NotifyCollectionChangedAction.Add:
                    foreach (ProfileActionShortcut shortcut in e.NewItems)
                    {
                        Globals.Logs.Add($"Action shortcut added: {shortcut.ShortcutName}", false);
                        shortcut.PropertyChanged += SaveSettingsOnPropertyChanged;
                        ((BaseViewModel)shortcut.Action).PropertyChanged += SaveSettingsOnPropertyChanged;
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (ProfileActionShortcut shortcut in e.OldItems)
                    {
                        Globals.Logs.Add($"Action shortcut removefd: {shortcut.ShortcutName}", false);
                        shortcut.PropertyChanged -= SaveSettingsOnPropertyChanged;
                        ((BaseViewModel)shortcut.Action).PropertyChanged -= SaveSettingsOnPropertyChanged;
                    }
                    break;
            }
            Globals.Instance.SaveSettings();
        }


        private void ProfileActions_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {

                case NotifyCollectionChangedAction.Add:
                    foreach (IProfileAction action in e.NewItems)
                    {
                        Globals.Logs.Add($"Action added: {action.ActionDescription}", false);
                        ((BaseViewModel)action).PropertyChanged += SaveSettingsOnPropertyChanged;
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (IProfileAction action in e.OldItems)
                    {
                        Globals.Logs.Add($"Action removed: {action.ActionDescription}", false);
                        ((BaseViewModel)action).PropertyChanged -= SaveSettingsOnPropertyChanged;
                    }
                    break;
            }
            Globals.Instance.SaveSettings();
        }

        readonly object _lockAssignments = new object();

        private void ApplicationProfileAssigments_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            bool taken = System.Threading.Monitor.TryEnter(_lockAssignments);
            if (!taken)
                return;
            try
            {
                SortableObservableCollection<ApplicationProfileAssignment> collection = (SortableObservableCollection<ApplicationProfileAssignment>)sender;
                switch (e.Action)
                {
                    case NotifyCollectionChangedAction.Add:

                        foreach (ApplicationProfileAssignment assignment in e.NewItems)
                        {


                            Globals.Logs.Add($"Application added: {assignment.Application.ApplicationName}", false);
                            assignment.PropertyChanged += SaveSettingsOnPropertyChanged;
                            ApplicationWatcher.AddProcess(assignment.Application);
                            assignment.Application.PropertyChanged += SaveSettingsOnPropertyChanged;
                        }

                        break;
                    case NotifyCollectionChangedAction.Remove:
                        foreach (ApplicationProfileAssignment assignment in e.OldItems)
                        {
                            Globals.Logs.Add($"Application removed: {assignment.Application.ApplicationName}", false);
                            assignment.PropertyChanged -= SaveSettingsOnPropertyChanged;


                            int removedPosition = assignment.Position;
                            foreach (ApplicationProfileAssignment a in collection)
                            {
                                if (a.Position >= removedPosition)
                                    a.Position = a.Position - 1;
                            }
                            ApplicationWatcher.RemoveProcess(assignment.Application);
                            assignment.Application.PropertyChanged -= SaveSettingsOnPropertyChanged;
                        }

                        break;
                    case NotifyCollectionChangedAction.Move:
                        int downFrom = e.NewStartingIndex;
                        int upFrom = e.OldStartingIndex;

                        if (e.OldStartingIndex == e.NewStartingIndex)
                            break;



                        foreach (ApplicationProfileAssignment assingment in collection)
                        {
                            int position = assingment.Position;
                            if (position == e.OldStartingIndex)
                            {
                                assingment.Position = e.NewStartingIndex;
                            }
                            else if (e.OldStartingIndex > e.NewStartingIndex && position < e.OldStartingIndex && position >= e.NewStartingIndex)
                            {
                                assingment.Position = position + 1;
                            }
                            else if (e.OldStartingIndex < e.NewStartingIndex && position > e.OldStartingIndex && position <= e.NewStartingIndex)
                            {
                                assingment.Position = position - 1;
                            }
                        }

                        break;
                }
                Globals.Instance.SaveSettings();
            }
            finally
            {
                if (taken)
                    System.Threading.Monitor.Exit(_lockAssignments);
            }
        }



        internal static bool ShouldSaveSettingsChange(object sender, string propertyName)
        {
            if (sender is ProfileActionBase && (propertyName == nameof(IProfileAction.ActionDescription)
                || propertyName == nameof(IProfileAction.CanSave) || propertyName == nameof(IProfileAction.CannotSaveMessage)))
                return false;
            return !(sender is DisplayAction && (propertyName == nameof(DisplayAction.ResolutionText)
                || propertyName == nameof(DisplayAction.RefreshRateText)));
        }

        private void SaveSettingsOnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (ShouldSaveSettingsChange(sender, e.PropertyName)) Globals.Instance.SaveSettings();
        }


        private void ShowLogs()
        {
            if (DialogService != null)
                DialogService.ShowDialogModal(_logsStorage, new System.Drawing.Size(700, 1000));
        }

        private void ShowLicense()
        {
            if (DialogService != null)
                DialogService.ShowDialogModal(new AutoActionsLicense(), new System.Drawing.Size(700, 1000));
        }




        private void BuyBeer()
        {
            Globals.OpenExternalUrl(Application.Current?.Resources["DonateLink"] as string);
        }
    }
}
