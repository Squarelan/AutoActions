// Vendored: BaseViewModel / DialogViewModelBase from CodectoryCore.UI.Wpf.
// BaseViewModel carries the DialogService injection point that view-models and
// the DialogService-based dialog flow rely on.
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CodectoryCore.UI.Wpf
{
    public class BaseViewModel : INotifyPropertyChanged
    {
        private DialogService _dialogService;

        /// <summary>
        /// Dialog service used to open modal dialogs. Lazily creates a default
        /// instance when nothing was injected: several view-models (Profile,
        /// ProfileActionShortcut, dialogs nested in items) are never assigned one
        /// explicitly, and their "add" commands must keep working.
        /// </summary>
        public DialogService DialogService
        {
            get => _dialogService ??= new DialogService();
            set => _dialogService = value;
        }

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
