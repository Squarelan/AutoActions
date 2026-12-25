using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AutoActions.ProjectResources;
using AutoActions.Theming;
using Microsoft.Win32;

namespace AutoActions
{
    /// <summary>
    /// Interaktionslogik für "App.xaml"
    /// </summary>
    ///
    public partial class App : Application
    {
        public static Theme Theme { get; set; } = Theme.Light;

        static Mutex mutex;
        static bool mutexOwned;

        [STAThread]
        public static void Main()
        {
            bool createNew = false;
            mutex = new Mutex(true, "{2846416C-610B-4A6B-A31C-A4AA6826E9BE}", out createNew);
            if (createNew)
            {
                mutexOwned = true;
            }
            else
            {
                try
                {
                    mutexOwned = mutex.WaitOne(TimeSpan.Zero, false);
                }
                catch (AbandonedMutexException)
                {
                    mutexOwned = true;
                }
            }

            if (mutexOwned)
            {
                var application = new App();
                application.InitializeComponent();
                // Last-resort logging: the app previously had NO global handlers, so
                // unhandled exceptions vanished silently or killed the process with
                // no trace in the log file.
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                    Globals.Logs.AddException(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "Unknown non-exception failure"));
                application.DispatcherUnhandledException += (s, e) =>
                {
                    Globals.Logs.AddException(e.Exception);
                    e.Handled = true; // keep the tray app alive; a UI hiccup must not kill HDR/audio automation
                };
                // Pick the UI theme from the current Windows setting before any window
                // is shown. Dark overrides are layered on top of the (light) defaults.
                ApplyWindowsTheme(application);
                // Remove the leftover "Update" folder from a previous auto-update. AutoUpdate()
                // copies the whole app there to run the updater from, but never cleans it up
                // afterwards, so it lingered in the install directory. Safe to delete on startup.
                CleanupUpdateFolder();
                Globals.Instance.LoadSettings();
                // Apply the saved UI language before any window is created.
                // Empty setting = follow the Windows system locale (automatic detection).
                LanguageOption.ApplyLanguage(Globals.Instance.Settings.Language);
                // Live light/dark switching: re-theme when Windows changes its app theme.
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                application.Run();
            }
            else
            {
                mutex.Dispose();
                mutex = null;
                MessageBox.Show(ProjectLocales.AlreadyRunning);
            }
        }

        private static void CleanupUpdateFolder()
        {
            string updatePath = System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "Update");
            if (!System.IO.Directory.Exists(updatePath))
                return;

            // Run cleanup asynchronously with brief retries so a just-exiting updater process
            // has time to release its executable handle without blocking startup.
            Task.Run(() =>
            {
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    try
                    {
                        if (!System.IO.Directory.Exists(updatePath))
                            return;
                        System.IO.Directory.Delete(updatePath, true);
                        return;
                    }
                    catch
                    {
                        Thread.Sleep(500);
                    }
                }
            });
        }

        /// <summary>
        /// Selects the UI theme based on the current Windows app theme. Light is the
        /// baked-in default (Controls/AppResources.xaml); when Windows is in dark mode
        /// the dark palette (Theming/DarkColors.xaml) is merged on top so that every
        /// DynamicResource brush reference resolves to its dark value. Must run before
        /// any window is created.
        /// </summary>
        private static void ApplyWindowsTheme(App application)
        {
            try
            {
                ApplyTheme(GetDetectedWindowsTheme());
            }
            catch
            {
                // Any failure (registry read, dictionary load) is non-fatal: fall back
                // to the light theme that is already in effect.
                Theme = Theme.Light;
            }
        }

        private static Theme GetDetectedWindowsTheme()
        {
            return AutoActions.Windows.UI.GetWindowsTheme() == AutoActions.Windows.WindowsTheme.Dark
                ? Theme.Dark
                : Theme.Light;
        }

        private static ResourceDictionary _darkColorsDictionary;

        /// <summary>
        /// Re-themes the whole app to the given theme: merges/removes the dark color
        /// dictionary, re-applies the WPF UI Fluent theme and repaints every open
        /// window's title bar. Called at startup and on live Windows theme changes.
        /// </summary>
        private static void ApplyTheme(Theme theme)
        {
            var application = Application.Current;
            if (application == null)
                return;

            Theme = theme;
            bool dark = theme == Theme.Dark;

            if (dark && _darkColorsDictionary == null)
            {
                _darkColorsDictionary = new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/Theming/DarkColors.xaml", UriKind.Absolute)
                };
                application.Resources.MergedDictionaries.Add(_darkColorsDictionary);
            }
            else if (!dark && _darkColorsDictionary != null)
            {
                application.Resources.MergedDictionaries.Remove(_darkColorsDictionary);
                _darkColorsDictionary = null;
            }

            FluentThemeSetup.Apply(theme);

            foreach (Window window in application.Windows)
            {
                try
                {
                    IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                    if (hwnd != IntPtr.Zero)
                        WinAPIFunctions.UseImmersiveDarkMode(hwnd, dark);
                }
                catch { }
            }
        }

        private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General)
                return;
            // SystemEvents raises on a system thread - theme changes must run on the UI thread.
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    Theme newTheme = GetDetectedWindowsTheme();
                    if (newTheme != Theme)
                        ApplyTheme(newTheme);
                }
                catch { }
            }));
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            // Apply the matching title bar to EVERY window (main window + all DialogService
            // dialogs) as its HWND is created, reading the theme live so windows opened
            // after a runtime theme switch also get the correct caption. The class handler
            // is registered unconditionally for that reason.
            EventManager.RegisterClassHandler(typeof(System.Windows.Window),
                System.Windows.Window.LoadedEvent,
                new RoutedEventHandler(OnAnyWindowLoaded));
            Views.AutoActionsMainView mainView = new Views.AutoActionsMainView();
            if (!Globals.Instance.Settings.StartMinimizedToTray)
                mainView.Show();
        }

        // Sets the immersive dark/light title bar on any window as it loads.
        private static void OnAnyWindowLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is System.Windows.Window window)
                {
                    IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                    WinAPIFunctions.UseImmersiveDarkMode(hwnd, Theme == Theme.Dark);
                }
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            if (mutex != null)
            {
                try
                {
                    if (mutexOwned)
                        mutex.ReleaseMutex();
                }
                catch { }
                finally
                {
                    mutexOwned = false;
                    mutex.Dispose();
                    mutex = null;
                }
            }
            base.OnExit(e);
        }
    }
}
