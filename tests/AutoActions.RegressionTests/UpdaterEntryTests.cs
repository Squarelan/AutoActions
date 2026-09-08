using System.Reflection;
using System.Runtime.ExceptionServices;

namespace AutoActions.RegressionTests;

internal static class UpdaterEntryTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Updater.EntryFailureIsNonzeroNoninteractiveAndCleansOwnedTemp", () => RejectEntry(_ => []));
        yield return ("Updater.EntryRejectsInvalidOptionalPidBeforeMutation", () => RejectEntry(f =>
            ["false", f.Archive, f.Install, "MissingFixtureExecutable", "not-a-pid"]));
        yield return ("Updater.EntryRejectsZeroPidBeforeMutation", () => RejectEntry(f =>
            ["false", f.Archive, f.Install, "MissingFixtureExecutable", "0"]));
        yield return ("Updater.EntryRejectsRestartPathTraversalBeforeMutation", () => RejectEntry(f =>
            ["false", f.Archive, f.Install, "../outside"]));
        yield return ("Updater.EntryRejectsExtraArgumentsBeforeMutation", () => RejectEntry(f =>
            ["false", f.Archive, f.Install, "MissingFixtureExecutable", "1", "unexpected"]));
    }

    private static void RejectEntry(Func<UpdaterTests.Fixture, string[]> arguments)
    {
        using var fixture = new UpdaterTests.Fixture();
        fixture.Put("installed.txt", "old");
        fixture.Pack([("installed.txt", "new")]);
        string outside = Path.Combine(fixture.Root, "outside.txt");
        File.WriteAllText(outside, "outside-sentinel");
        string temporaryRoot = Directory.CreateDirectory(Path.Combine(fixture.Root, "updater-temp")).FullName;
        string unrelated = Path.Combine(temporaryRoot, "unrelated", "keep.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(unrelated)!);
        File.WriteAllText(unrelated, "keep-unrelated-temp");
        string? previousTemp = Environment.GetEnvironmentVariable("TEMP");
        string? previousTmp = Environment.GetEnvironmentVariable("TMP");
        int previousExitCode = Environment.ExitCode;
        try
        {
            Environment.SetEnvironmentVariable("TEMP", temporaryRoot);
            Environment.SetEnvironmentVariable("TMP", temporaryRoot);
            Environment.ExitCode = 0;
            Check.True(string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())),
                temporaryRoot, StringComparison.OrdinalIgnoreCase), "Refuse to invoke Main outside the isolated temporary root.");
            MethodInfo main = UpdaterTests.UpdaterProgram.GetMethod("Main", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
            int exitCode = 0;
            Exception? failure = null;
            try
            {
                exitCode = Task.Run(() =>
                {
                    object? result = UpdaterTests.Invoke(main, [arguments(fixture)]);
                    return result is int code ? code : Environment.ExitCode;
                }).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            }
            catch (Exception exception) { failure = exception; }

            Check.Equal("old", fixture.Read("installed.txt"), "Reject invalid entry arguments before modifying the installation.");
            Check.Equal("outside-sentinel", File.ReadAllText(outside));
            Check.Equal("keep-unrelated-temp", File.ReadAllText(unrelated), "Cleanup must not delete an unrelated temporary directory.");
            Check.Equal(1, Directory.EnumerateFiles(temporaryRoot, "*", SearchOption.AllDirectories).Count(), "Updater temporary files must be cleaned on failure.");
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
            Check.True(exitCode != 0, "Updater failures must return a nonzero exit code without ReadKey or an unhandled exception.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TEMP", previousTemp);
            Environment.SetEnvironmentVariable("TMP", previousTmp);
            Environment.ExitCode = previousExitCode;
        }
    }
}
