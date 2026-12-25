using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace AutoActions.Views
{
    /// <summary>
    /// Interaktionslogik für HDRProfileInfoView.xaml
    /// </summary>
    public partial class AutoActionsLicenseView : UserControl
    {
        public AutoActionsLicenseView()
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
