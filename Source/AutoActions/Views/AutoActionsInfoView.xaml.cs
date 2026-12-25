using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace AutoActions.Views
{
    /// <summary>
    /// Interaktionslogik für HDRProfileInfoView.xaml
    /// </summary>
    public partial class AutoActionsInfoView : UserControl
    {
        public AutoActionsInfoView()
        {
            InitializeComponent();
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            Globals.OpenExternalUrl(e.Uri?.AbsoluteUri);
            e.Handled = true;
        }


    }
}
