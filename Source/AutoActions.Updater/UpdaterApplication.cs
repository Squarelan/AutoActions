#nullable enable
using System;
using System.Threading.Tasks;
using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace AutoActions.Updater;

internal static class UpdaterApplication
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--headless")
            return Program.Run(args[1..]).ExitCode;

        try
        {
            UpdaterStrings.InitializeLanguage();
            var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            application.Resources = CreateResources(ApplicationThemeManager.GetSystemTheme() == SystemTheme.Dark);
            var window = new UpdaterWindow(args);
            int exitCode = 0;
            if (args.Length != 0) window.Loaded += StartUpdate;
            application.Run(window);
            return exitCode;

            async void StartUpdate(object sender, RoutedEventArgs e)
            {
                window.Loaded -= StartUpdate;
                var progress = new Progress<UpdateProgress>(window.ApplyProgress);
                UpdateResult result;
                try { result = await Task.Run(() => Program.Run(args, progress)); }
                catch (Exception error) { result = new UpdateResult(1, error, window.CurrentStage, false, false); }
                exitCode = result.ExitCode;
                window.Complete(result);
            }
        }
        catch (Exception error)
        {
            MessageBox.Show(UpdaterStrings.StartupError + "\n\n" + error,
                UpdaterStrings.WindowTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    internal static ResourceDictionary CreateResources(bool dark)
    {
        var resources = new ResourceDictionary();
        resources.MergedDictionaries.Add(new ThemesDictionary { Theme = dark ? ApplicationTheme.Dark : ApplicationTheme.Light });
        resources.MergedDictionaries.Add(new ControlsDictionary());
        resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/AutoActions.Updater;component/Controls/AppResources.xaml", UriKind.Relative)
        });
        if (dark) resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/AutoActions.Updater;component/Theming/DarkColors.xaml", UriKind.Relative)
        });
        return resources;
    }
}
