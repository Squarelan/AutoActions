using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AutoActions.ProjectResources;

namespace AutoActions.RegressionTests;

internal static class FluentShellTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Fluent.MainShell.xaml_navigation_contract_without_daemon", NavigationContract);
    }

    private static void NavigationContract()
    {
        LanguageOption.ApplyLanguage("zh-Hans");
        string file = SourcePath("Source/AutoActions/Views/AutoActionsMainView.xaml");
        XElement root = XDocument.Load(file).Root!;
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        Check.Equal("{StaticResource FluentWindowStyle}", (string?)root.Attribute("Style"));
        Check.Equal("1080", (string?)root.Attribute("Width"));
        Check.Equal("720", (string?)root.Attribute("Height"));
        Check.Equal("800", (string?)root.Attribute("MinWidth"));
        Check.Equal("560", (string?)root.Attribute("MinHeight"));
        XElement navigation = root.Descendants(wpf + "TabControl").Single(element =>
            (string?)element.Attribute(x + "Name") == "MainNavigation" || (string?)element.Attribute("Name") == "MainNavigation");
        XElement[] items = navigation.Elements(wpf + "TabItem").ToArray();
        Check.Equal(5, items.Length, "Keep all five real main-window navigation entries.");
        var names = new HashSet<string>();
        foreach (XElement item in items)
        {
            string? tag = (string?)item.Attribute("Tag");
            Check.True(!string.IsNullOrWhiteSpace(tag), "Each main navigation entry needs its localized tag.");
            Check.Equal(tag, (string?)item.Attribute("AutomationProperties.Name"), "Navigation must expose its complete localized accessible name.");
            Match match = Regex.Match(tag!, @"ProjectLocales[.]([A-Za-z0-9_]+)");
            Check.True(match.Success, "Navigation labels must come from the real localization resources.");
            var resource = typeof(ProjectLocales).GetProperty(match.Groups[1].Value, BindingFlags.Public | BindingFlags.Static);
            string? text = resource?.GetValue(null) as string;
            Check.True(text != null && text.Any(character => character >= '一' && character <= '鿿'), "The navigation label must resolve to Chinese.");
            Check.True(names.Add(text!), "Navigation names must be distinct.");
        }
        Console.WriteLine($"SOURCE {file}: five localized navigation entries verified as XML only; the production window/daemon was not constructed.");
    }

    private static string SourcePath(string relative, [CallerFilePath] string caller = "")
    {
        string root = Environment.GetEnvironmentVariable("AUTOACTIONS_UI_SOURCE_ROOT")
            ?? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(caller)!, "..", ".."));
        string path = Path.Combine(root, relative);
        Check.True(File.Exists(path), $"Source contract requires {path}; set AUTOACTIONS_UI_SOURCE_ROOT when running moved test binaries.");
        return path;
    }
}
