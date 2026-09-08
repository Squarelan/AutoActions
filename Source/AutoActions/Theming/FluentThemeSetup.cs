using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace AutoActions.Theming
{
    public static class FluentThemeSetup
    {
        public static void Initialize() => Apply(App.Theme);

        public static void Apply(Theme theme)
        {
            try
            {
                ApplicationTheme applicationTheme = theme == Theme.Dark
                    ? ApplicationTheme.Dark
                    : ApplicationTheme.Light;

                // DWM backdrop setup remains owned by MicaBackdropHelper.
                ApplicationThemeManager.Apply(applicationTheme, WindowBackdropType.None, false);
                if (Application.Current?.TryFindResource("AccentBrush") is SolidColorBrush accent)
                    ApplicationAccentColorManager.Apply(accent.Color, applicationTheme, false);
            }
            catch
            {
                // Appearance failures must not prevent the application from opening.
            }
        }
    }
}
