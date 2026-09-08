using System.Text.Json;
using AutoActions.Updater;

namespace AutoActions.RegressionTests;

internal static class UpdaterManifestTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Updater.ManifestDoesNotInstantiateNamedTypes", DoesNotInstantiateNamedTypes);
        yield return ("Updater.ManifestWritesPlainJson", WritesPlainJson);
        yield return ("Updater.ManifestRejectsNullRoot", RejectsNullRoot);
        yield return ("Updater.ManifestRejectsNullDeletionListBeforeMutation", RejectsNullDeletionListBeforeMutation);
    }

    private static void DoesNotInstantiateNamedTypes()
    {
        using var directory = new TestDirectory();
        string file = Path.Combine(directory.Path, "UpdateData.json");
        ManifestProbe.Constructed = false;
        string typeName = JsonSerializer.Serialize(typeof(ManifestProbe).AssemblyQualifiedName);
        File.WriteAllText(file, "{\"$type\":" + typeName + ",\"FilesToDelete\":[\"de/obsolete.txt\"]}");
        UpdateData data = UpdateData.LoadFromFile(file);
        Check.False(ManifestProbe.Constructed, "Reading a manifest must not execute a constructor selected by $type.");
        Check.Equal(typeof(UpdateData), data.GetType());
        Check.Equal("de/obsolete.txt", data.FilesToDelete.Single());
    }

    private static void WritesPlainJson()
    {
        using var directory = new TestDirectory();
        string file = Path.Combine(directory.Path, "UpdateData.json");
        UpdateData.SaveUpdateData(new UpdateData { FilesToDelete = ["de/obsolete.txt"] }, file);
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        Check.False(document.RootElement.TryGetProperty("$type", out _), "New manifests must not carry CLR type names.");
        Check.Equal("de/obsolete.txt", document.RootElement.GetProperty("FilesToDelete")[0].GetString());
    }

    private static void RejectsNullRoot()
    {
        using var directory = new TestDirectory();
        string file = Path.Combine(directory.Path, "UpdateData.json");
        File.WriteAllText(file, "null");
        Check.Throws<InvalidDataException>(() => UpdateData.LoadFromFile(file));
    }

    private static void RejectsNullDeletionListBeforeMutation()
    {
        using var fixture = new UpdaterTests.Fixture();
        fixture.Put("app.txt", "old-app");
        fixture.Pack([("app.txt", "new-app")], manifest: "{\"FilesToDelete\":null}");
        Check.Throws<InvalidDataException>(() => UpdaterTests.Apply(fixture));
        Check.Equal("old-app", fixture.Read("app.txt"));
    }

    public sealed class ManifestProbe : UpdateData
    {
        public static bool Constructed { get; set; }
        public ManifestProbe() => Constructed = true;
    }
}
