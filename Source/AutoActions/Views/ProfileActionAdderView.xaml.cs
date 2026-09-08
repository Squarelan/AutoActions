using System.Windows;
using System.Windows.Controls;

namespace AutoActions.Views
{
    public partial class ProfileActionAdderView : UserControl
    {
        public ProfileActionAdderView()
        {
            InitializeComponent();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Window.GetWindow(this)?.Close();
        }
    }
}
