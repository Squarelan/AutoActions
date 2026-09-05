// Vendored: BaseViewModel / DialogViewModelBase from CodectoryCore.UI.Wpf.
// BaseViewModel carries the DialogService injection point that view-models and
// the DialogService-based dialog flow rely on.
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CodectoryCore.UI.Wpf
{
    public class BaseViewModel : INotifyPropertyChanged
    {
        /// <summary>
        /// Dialog service injected into view-models / views (plain property on
        /// view-models; the window/user-control bases expose it as a DP so XAML
        /// property-element bindings work).
        /// </summary>
        public DialogService DialogService { get; set; }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Base class for dialog view-models resolved via DataTemplate by DialogService.
    /// Carries the dialog window title and the close callback used by the
    /// dialog views' OK/Cancel commands.
    /// </summary>
    public class DialogViewModelBase : BaseViewModel
    {
        private string _title = string.Empty;

        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(); }
        }

        public void CloseDialog(System.Windows.Window window)
            => window?.Close();
    }
}
