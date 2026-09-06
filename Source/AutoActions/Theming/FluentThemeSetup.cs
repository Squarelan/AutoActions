using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace AutoActions.Theming
{
    /// <summary>
    /// One-time WPF UI (Fluent) appearance setup. Drives WPF UI from the same theme we
    /// already detected from the Windows registry (<see cref="App.Theme"/>), so the Fluent
    /// controls match the rest of the app, and forces the project's red accent (#FF6666)
    /// instead of the Windows accent colour.
    ///
    /// Isolated on purpose: if it ever fails to compile against the installed WPF-UI
    /// version, removing this file (and the call in App.Main) lets the app still build.
    /// </summary>
    public static class FluentThemeSetup
    {
        private static readonly Color AccentRed = Color.FromRgb(0xFF, 0x66, 0x66);

        public static void Initialize()
        {
            try
            {
                Apply(AutoActions.App.Theme);
            }
            catch
            {
                // Non-fatal: fall back to WPF UI defaults.
            }
        }

        /// <summary>
        /// (Re-)applies the given theme to all WPF UI controls. Safe to call again
        /// at runtime when the Windows theme changes (live light/dark switching).
        /// </summary>
        public static void Apply(Theme theme)
        {
            try
            {
                ApplicationTheme applicationTheme = theme == Theme.Dark
                    ? ApplicationTheme.Dark
                    : ApplicationTheme.Light;

                // Explicitly apply the detected theme (do NOT rely on WPF UI's own system
                // detection, which did not match). WPF UI's own backdrop application stays
                // OFF (WindowBackdropType.None): the Mica backdrop is applied directly via
                // DWM in CodectoryCoreShim's MicaBackdropHelper, which also handles the
                // transparent render target and falls back cleanly on old systems.
                ApplicationThemeManager.Apply(applicationTheme, WindowBackdropType.None, false);
                ApplicationAccentColorManager.Apply(AccentRed, applicationTheme, false);
            }
            catch
            {
                // Non-fatal: fall back to WPF UI defaults.
            }
        }
    }
}
