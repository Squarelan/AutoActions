using System.IO.Compression;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using AutoActions.Updater;

namespace AutoActions.RegressionTests;

internal static class UpdaterTests
{
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal static readonly Type UpdaterProgram = typeof(UpdateData).Assembly.GetType("AutoActions.Updater.Program", true)!;

    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Updater.PreservesSatelliteDirectories", PreservesSatelliteDirectories);
        yield return ("Updater.RollbackAfterReplacementFailure", RollbackAfterReplacementFailure);
        yield return ("Updater.RollbackAfterDeletionFailure", RollbackAfterDeletionFailure);
        yield return ("Updater.DeletesRelativeSubdirectoryFileOnly", DeletesRelativeSubdirectoryFileOnly);
        yield return ("Updater.RejectsArchiveTraversal", RejectsArchiveTraversal);
        foreach (string value in new[] { "../outside.txt", @"..\outside.txt", "C:outside.txt", "file.txt:stream", "" })
        {
            string deletion = value;
            yield return ($"Updater.RejectsDeletionPath[{deletion}]", () => RejectsDeletionPath(deletion));
        }
        yield return ("Updater.RejectsAbsoluteDeletionPath", () => RejectsDeletionPath(null));
    }

    private static void PreservesSatelliteDirectories()
    {
        using var fixture = new Fixture();
        fixture.Put("UserSettings.json", "keep-settings");
        fixture.Pack([
            ("zh-Hans/AutoActions.ProjectResources.resources.dll", "simplified"),
            ("zh-Hant/AutoActions.ProjectResources.resources.dll", "traditional"),
            ("de/AutoActions.ProjectResources.resources.dll", "german")]);
        Apply(fixture);
        Check.Equal("simplified", fixture.Read("zh-Hans/AutoActions.ProjectResources.resources.dll"));
        Check.Equal("traditional", fixture.Read("zh-Hant/AutoActions.ProjectResources.resources.dll"));
        Check.Equal("german", fixture.Read("de/AutoActions.ProjectResources.resources.dll"));
        Check.Equal("keep-settings", fixture.Read("UserSettings.json"));
        Check.False(File.Exists(Path.Combine(fixture.Install, "AutoActions.ProjectResources.resources.dll")));
        Check.False(File.Exists(Path.Combine(fixture.Install, "UpdateData.json")));
    }

    private static void RollbackAfterReplacementFailure()
    {
        using var fixture = new Fixture();
        fixture.Put("app.txt", "old-app");
        fixture.Put("locked/blocked.txt", "old-blocked");
        fixture.Pack([("app.txt", "new-app"), ("added.txt", "new-file"), ("locked/blocked.txt", "new-blocked")]);
        using var locked = new FileStream(Path.Combine(fixture.Install, "locked/blocked.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
        bool rejected = false;
        try { Apply(fixture); }
        catch (IOException) { rejected = true; }
        catch (UnauthorizedAccessException) { rejected = true; }
        Check.True(rejected, "The locked destination must reject replacement.");
        Check.Equal("old-app", fixture.Read("app.txt"), "A failed replacement must restore files already replaced.");
        Check.Equal("old-blocked", fixture.Read("locked/blocked.txt"));
        Check.False(File.Exists(Path.Combine(fixture.Install, "added.txt")), "Rollback must remove newly installed files.");
    }

    private static void RollbackAfterDeletionFailure()
    {
        using var fixture = new Fixture();
        fixture.Put("app.txt", "old-app");
        fixture.Put("obsolete.txt", "keep-on-failure");
        fixture.Pack([("app.txt", "new-app"), ("added.txt", "new-file")], ["obsolete.txt"]);
        using var locked = new FileStream(Path.Combine(fixture.Install, "obsolete.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
        Check.Throws<IOException>(() => Apply(fixture));
        Check.Equal("old-app", fixture.Read("app.txt"), "Deletion failure must roll back replacement, not leave a mixed installation.");
        Check.Equal("keep-on-failure", fixture.Read("obsolete.txt"));
        Check.False(File.Exists(Path.Combine(fixture.Install, "added.txt")));
    }

    private static void DeletesRelativeSubdirectoryFileOnly()
    {
        using var fixture = new Fixture();
        fixture.Put("obsolete.txt", "keep-root");
        fixture.Put("de/obsolete.txt", "remove-nested");
        fixture.Pack([], ["de/obsolete.txt"]);
        Apply(fixture);
        Check.True(File.Exists(Path.Combine(fixture.Install, "obsolete.txt")), "A nested deletion must not delete its root-level namesake.");
        Check.Equal("keep-root", fixture.Read("obsolete.txt"));
        Check.False(File.Exists(Path.Combine(fixture.Install, "de/obsolete.txt")));
    }

    private static void RejectsDeletionPath(string? deletion)
    {
        using var fixture = new Fixture();
        string outside = Path.Combine(fixture.Root, "outside.txt");
        File.WriteAllText(outside, "outside-sentinel");
        fixture.Put("app.txt", "old-app");
        fixture.Put("outside.txt", "inside-sentinel");
        fixture.Pack([("app.txt", "new-app")], [deletion ?? outside]);
        Check.Throws<InvalidDataException>(() => Apply(fixture));
        Check.Equal("old-app", fixture.Read("app.txt"), "Validate the deletion manifest before changing installed files.");
        Check.Equal("inside-sentinel", fixture.Read("outside.txt"));
        Check.Equal("outside-sentinel", File.ReadAllText(outside));
    }

    private static void RejectsArchiveTraversal()
    {
        using var fixture = new Fixture();
        string outside = Path.Combine(fixture.Root, "outside.txt");
        File.WriteAllText(outside, "outside-sentinel");
        fixture.Put("app.txt", "old-app");
        fixture.Pack([("app.txt", "new-app"), ("../outside.txt", "must-not-escape")]);
        Check.Throws<IOException>(() => Apply(fixture));
        Check.Equal("outside-sentinel", File.ReadAllText(outside));
        Check.Equal("old-app", fixture.Read("app.txt"));
    }

    internal static void Apply(Fixture fixture, string? processName = null, int? processId = null)
    {
        MethodInfo method = UpdaterProgram.GetMethods(StaticMembers)
            .Where(m => m.Name == "Update" && m.GetParameters().Length is 3 or 4)
            .OrderByDescending(m => m.GetParameters().Length).First();
        FieldInfo temporaryFolder = UpdaterProgram.GetField("temporaryFolder", StaticMembers)!;
        object? previous = temporaryFolder.GetValue(null);
        temporaryFolder.SetValue(null, fixture.Staging);
        string name = processName ?? "UpdaterFixture_" + Guid.NewGuid().ToString("N");
        // Exercise the existing three-argument implementation until the optional PID is added.
        object?[] arguments = method.GetParameters().Length == 4
            ? [fixture.Archive, fixture.Install, name, processId]
            : [fixture.Archive, fixture.Install, name];
        try { Invoke(method, arguments); }
        finally { temporaryFolder.SetValue(null, previous); }
    }

    internal static object? Invoke(MethodInfo method, object?[] arguments)
    {
        try { return method.Invoke(null, arguments); }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    internal sealed class Fixture : IDisposable
    {
        private readonly TestDirectory directory = new();
        public string Root => directory.Path;
        public string Install { get; }
        public string Staging { get; }
        public string Archive => Path.Combine(Root, "payload.zip");

        public Fixture()
        {
            Install = Directory.CreateDirectory(Path.Combine(Root, "install")).FullName;
            Staging = Directory.CreateDirectory(Path.Combine(Root, "staging")).FullName;
        }

        public void Put(string relativePath, string content)
        {
            string file = Path.Combine(Install, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }

        public string Read(string relativePath) => File.ReadAllText(Path.Combine(Install, relativePath));

        public void Pack((string Name, string Text)[] files, string[]? deleted = null, string? manifest = null)
        {
            using var archive = ZipFile.Open(Archive, ZipArchiveMode.Create);
            Add("UpdateData.json", manifest ?? JsonSerializer.Serialize(new { FilesToDelete = deleted ?? [] }));
            foreach (var file in files) Add(file.Name, file.Text);
            void Add(string name, string text)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        public void Dispose() => directory.Dispose();
    }
}
