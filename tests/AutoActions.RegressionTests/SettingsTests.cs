using System.IO;
using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using Newtonsoft.Json;

namespace AutoActions.RegressionTests;

internal static class SettingsTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Settings.round_trip_preserves_action_types_and_user_paths", RoundTrip);
        yield return ("Settings.atomic_replace_allows_existing_readers", AtomicReplaceWithReader);
        yield return ("Settings.failed_save_preserves_previous_file", FailedSavePreservesFile);
        yield return ("Settings.rejects_unapproved_polymorphic_types", RejectForeignType);
        yield return ("Settings.rejects_null_document", RejectNull);
    }

    private static void RoundTrip()
    {
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        var settings = new UserAppSettings { Language = "zh-Hans" };
        var profile = new Profile { Name = "AutoHDR compatibility" };
        profile.ApplicationStarted.Add(new RunProgramAction { FilePath = @"C:\AutoHDR tools\run.exe" });
        settings.ApplicationProfiles.Add(profile);
        UserAppSettings.SaveSettings(settings, file);
        var restored = UserAppSettings.ReadSettings(file);
        Check.Equal("zh-Hans", restored.Language);
        Check.Equal(profile.Name, restored.ApplicationProfiles[0].Name);
        Check.Equal(profile.GUID, restored.ApplicationProfiles[0].GUID);
        Check.True(restored.ApplicationProfiles[0].ApplicationStarted[0] is RunProgramAction);
        Check.Equal(@"C:\AutoHDR tools\run.exe", ((RunProgramAction)restored.ApplicationProfiles[0].ApplicationStarted[0]).FilePath);
    }

    private static void AtomicReplaceWithReader()
    {
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        var settings = new UserAppSettings { Language = "en" };
        UserAppSettings.SaveSettings(settings, file);
        using var oldFile = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        settings.Language = "zh-Hant";
        UserAppSettings.SaveSettings(settings, file);
        Check.Equal("zh-Hant", UserAppSettings.ReadSettings(file).Language);
        using var reader = new StreamReader(oldFile);
        Check.True(reader.ReadToEnd().Contains("\"en\""), "An existing reader must retain the complete previous file.");
    }

    private static void FailedSavePreservesFile()
    {
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        var settings = new UserAppSettings { Language = "en" };
        UserAppSettings.SaveSettings(settings, file);
        string original = File.ReadAllText(file);
        using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            settings.Language = "de";
            Check.Throws<IOException>(() => UserAppSettings.SaveSettings(settings, file));
            Check.Equal(original, File.ReadAllText(file));
        }
        Check.Equal(1, Directory.GetFiles(temp.Path).Length, "A failed save must not leave staging files.");
    }

    private static void RejectForeignType()
    {
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        string typeName = typeof(UnexpectedAction).AssemblyQualifiedName!;
        string json = "{\"ApplicationProfiles\":[{\"ApplicationStarted\":[{\"$type\":"
            + JsonConvert.SerializeObject(typeName) + "}]}]}";
        File.WriteAllText(file, json);
        Check.Throws<JsonSerializationException>(() => UserAppSettings.ReadSettings(file));
        Check.Equal(0, UnexpectedAction.Created, "An unapproved action constructor must not run.");
    }

    private static void RejectNull()
    {
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(file, "null");
        Check.Throws<JsonSerializationException>(() => UserAppSettings.ReadSettings(file));
    }

    public sealed class UnexpectedAction : ProfileActionBase
    {
        public static int Created;
        public UnexpectedAction() => Created++;
        public override string ActionDescription => "Unapproved test action";
        public override string ActionTypeName => "Unapproved";
        public override bool CanSave => true;
        public override string CannotSaveMessage => string.Empty;
        public override ActionEndResult RunAction(ApplicationChangedType changedType) => new(true);
    }
}
