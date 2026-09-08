using System.Diagnostics;

namespace AutoActions.RegressionTests;

internal sealed class OwnedProgram : IDisposable
{
    private readonly TestDirectory directory = new();
    private readonly string name = "ActionFixture_" + Guid.NewGuid().ToString("N");
    public string FilePath { get; }

    public OwnedProgram()
    {
        string assembly = typeof(OwnedProgram).Assembly.Location;
        string apphost = Path.ChangeExtension(assembly, ".exe");
        byte[] image = File.ReadAllBytes(apphost);
        int optionalHeader = BitConverter.ToInt32(image, 0x3c) + 24;
        Check.Equal((ushort)2, BitConverter.ToUInt16(image, optionalHeader + 68), "The fixture must be a windowless GUI executable.");
        foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(assembly)!))
            File.Copy(file, Path.Combine(directory.Path, Path.GetFileName(file)));
        FilePath = Path.Combine(directory.Path, name + ".exe");
        File.Copy(apphost, FilePath);
    }

    public Process WaitForProcess()
    {
        Process? owned = null;
        Check.True(SpinWait.SpinUntil(() =>
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                if (string.Equals(process.MainModule?.FileName, FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    owned = process;
                    return true;
                }
                process.Dispose();
            }
            return false;
        }, TimeSpan.FromSeconds(5)), "Owned fixture did not start.");
        return owned!;
    }

    public void Dispose()
    {
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                if (string.Equals(process.MainModule?.FileName, FilePath, StringComparison.OrdinalIgnoreCase) && !process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
        }
        directory.Dispose();
    }
}
