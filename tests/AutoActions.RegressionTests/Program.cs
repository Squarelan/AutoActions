using System.Reflection;

namespace AutoActions.RegressionTests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--fixture", "wait"])
        {
            Thread.Sleep(TimeSpan.FromMinutes(2));
            return 0;
        }
        if (args is ["--fixture", "fail"]) return 7;
        var cases = DiscoverCases().ToArray();
        if (args is ["--case", var name])
        {
            try
            {
                cases.Single(test => test.Name == name).Body();
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
        }
        if (args is ["--filter", var filter])
            cases = cases.Where(test => test.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        else if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: AutoActions.RegressionTests [--filter text]");
            return 2;
        }
        if (cases.Length == 0)
        {
            Console.Error.WriteLine("No regression cases selected.");
            return 2;
        }

        int failed = 0;
        foreach (var test in cases)
        {
            using var child = TestProcess.Start("--case", test.Name);
            var output = child.StandardOutput.ReadToEndAsync();
            var error = child.StandardError.ReadToEndAsync();
            bool exited = child.WaitForExit(30000);
            if (!exited)
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit();
            }
            string details = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();
            bool passed = exited && child.ExitCode == 0;
            Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {test.Name}");
            if (!passed)
            {
                failed++;
                Console.WriteLine(exited ? $"Exit code: {child.ExitCode}" : "Timed out after 30 seconds.");
                Console.WriteLine(details.Length <= 2500 ? details : details[..2500]);
            }
        }
        Console.WriteLine($"Results: {cases.Length - failed} passed, {failed} failed, {cases.Length} total.");
        return failed == 0 ? 0 : 1;
    }

    private static IEnumerable<(string Name, Action Body)> DiscoverCases()
    {
        foreach (Type type in typeof(Program).Assembly.GetTypes().OrderBy(type => type.Name))
        {
            MethodInfo? method = type.GetMethod("Cases", BindingFlags.Public | BindingFlags.Static);
            if (method?.ReturnType == typeof(IEnumerable<(string Name, Action Body)>))
                foreach (var item in (IEnumerable<(string Name, Action Body)>)method.Invoke(null, null)!)
                    yield return item;
        }
    }
}
