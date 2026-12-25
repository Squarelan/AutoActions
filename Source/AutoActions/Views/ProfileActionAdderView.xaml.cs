using System.Windows;
using System.Windows.Controls;

namespace AutoActions.Views
{
    public partial class ProfileActionAdderView : UserControl
    {
        public ProfileActionAdderView()
        {
            InitializeComponent();
            Unloaded += (_, _) =>
            {
                if (DataContext is AutoActions.Profiles.Actions.ProfileActionAdder adder)
                    adder.DetachListeners();
            };
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is AutoActions.Profiles.Actions.ProfileActionAdder adder)
                adder.DetachListeners();
            Window.GetWindow(this)?.Close();
        }
    }
}
