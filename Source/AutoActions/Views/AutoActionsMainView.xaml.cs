using CodectoryCore.UI.Wpf;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace AutoActions.Views
{
    public partial class AutoActionsMainView : MainWindowBase
    {
        private readonly DispatcherTimer _placementSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        private bool _placementRestored;
        private bool _restoringPlacement;
        private bool _placementDirty;

        public AutoActionsMainView() : this(true) { }

        internal AutoActionsMainView(bool initializeContent)
        {
            _placementSaveTimer.Tick += (sender, args) => FlushWindowPlacement();
            if (initializeContent) InitializeComponent();
            Globals.Instance.SettingsLoaded += Instance_SettingsLoaded;
            IsVisibleChanged += Window_IsVisibleChanged;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            RestoreWindowPlacement();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_placementRestored) RestoreWindowPlacement();
        }

        private void Instance_SettingsLoaded(object sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.CheckAccess()) RestoreWindowPlacement();
            else Dispatcher.BeginInvoke(new Action(RestoreWindowPlacement));
        }

        private void RestoreWindowPlacement()
        {
            if (_restoringPlacement || !Globals.Instance.SettingsLoadedOnce || Globals.Instance.Settings == null) return;
            _placementSaveTimer.Stop();
            _restoringPlacement = true;
            try
            {
                WindowPlacement.Restore(this, Globals.Instance.Settings);
                _placementRestored = true;
            }
            catch (Exception exception)
            {
                Globals.Logs.AddException(exception);
            }
            finally { _restoringPlacement = false; }
            RememberWindowPlacement();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            RememberWindowPlacement();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            RememberWindowPlacement();
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            RememberWindowPlacement();
        }

        private void RememberWindowPlacement()
        {
            if (!_placementRestored || _restoringPlacement || Globals.Instance.Settings == null) return;
            if (!WindowPlacement.Capture(this, Globals.Instance.Settings)) return;
            _placementDirty = true;
            _placementSaveTimer.Stop();
            _placementSaveTimer.Start();
        }

        private void FlushWindowPlacement()
        {
            _placementSaveTimer.Stop();
            if (!_placementRestored || _restoringPlacement || Globals.Instance.Settings == null) return;
            _placementDirty |= WindowPlacement.Capture(this, Globals.Instance.Settings);
            if (!_placementDirty) return;
            _placementDirty = !Globals.Instance.SaveSettings();
        }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            FlushWindowPlacement();
        }

        private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!_placementRestored) return;
            if (IsVisible) RestoreWindowPlacement();
            else FlushWindowPlacement();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Persist before the XAML ClosingCommand can shut down the daemon/application.
            FlushWindowPlacement();
            base.OnClosing(e);
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            e.Cancel = true;
            this.Hide();
        }

        protected override void OnClosed(EventArgs e)
        {
            _placementSaveTimer.Stop();
            Globals.Instance.SettingsLoaded -= Instance_SettingsLoaded;
            base.OnClosed(e);
        }
    }
}
