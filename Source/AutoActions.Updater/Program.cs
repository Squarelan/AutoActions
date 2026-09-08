#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace AutoActions.Updater;

internal static class Program
{
    private static string temporaryFolder = string.Empty;

    private static int Main(string[] args) => Run(args).ExitCode;

    internal static UpdateResult Run(string[] args, IProgress<UpdateProgress>? progress = null)
    {
        string? ownedWorkspace = null;
        string? workspaceRoot = null;
        bool preserveWorkspace = false, filesInstalled = false, applicationStarted = false;
        Exception? error = null;
        UpdateStage stage = UpdateStage.Preparing, failedStage = UpdateStage.Preparing;
        void Report(UpdateProgress update)
        {
            stage = update.Stage;
            progress?.Report(update);
        }
        try
        {
            if (args.Length is not (4 or 5) || !bool.TryParse(args[0], out bool download))
                throw new ArgumentException("Usage: AutoActions.Updater [--headless] <download> <zip-or-url> <installation> <process-name> [pid]");
            if (string.IsNullOrWhiteSpace(args[1])) throw new ArgumentException("An update source is required.");
            int? processId = null;
            if (args.Length == 5)
            {
                if (!int.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out int pid) || pid <= 0 || pid == Environment.ProcessId)
                    throw new ArgumentException("The optional PID must identify a different, positive process ID.");
                processId = pid;
            }
            string installation = UpdatePaths.Root(args[2]);
            if (!Directory.Exists(installation)) throw new DirectoryNotFoundException(installation);
            string executable = UpdatePaths.RestartExecutable(installation, args[3]);
            Report(new(UpdateStage.Preparing, installation));
            workspaceRoot = TemporaryRoot();
            ownedWorkspace = GetTemporaryDirectory();
            temporaryFolder = ownedWorkspace;
            Console.WriteLine("Updating AutoActions...");
            string zip = GetZip(download, args[1], Report);
            Update(zip, installation, args[3], processId, Report);
            filesInstalled = true;
            Report(new(UpdateStage.Restarting, executable));
            executable = UpdatePaths.RestartExecutable(installation, args[3]);
            if (!File.Exists(executable)) throw new FileNotFoundException("The updated executable is missing.", executable);
            using Process restarted = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                WorkingDirectory = installation
            }) ?? throw new InvalidOperationException("Could not restart the updated application.");
            applicationStarted = true;
        }
        catch (Exception exception)
        {
            failedStage = stage;
            error = exception;
            preserveWorkspace = exception is UpdateRollbackException;
            Console.Error.WriteLine(exception);
        }
        finally
        {
            if (ownedWorkspace is not null && workspaceRoot is not null && !preserveWorkspace)
            {
                try
                {
                    Report(new(UpdateStage.CleaningTemporary));
                    UpdatePaths.DeleteOwnedWorkspace(workspaceRoot, ownedWorkspace);
                }
                catch (Exception cleanupFailure)
                {
                    if (error is null) { failedStage = UpdateStage.CleaningTemporary; error = cleanupFailure; }
                    else error = new AggregateException(error, cleanupFailure);
                    Console.Error.WriteLine($"Could not clean updater workspace {ownedWorkspace}: {cleanupFailure}");
                }
            }
            temporaryFolder = string.Empty;
        }
        Report(new(error is null ? UpdateStage.Completed : UpdateStage.Failed));
        return new(error is null ? 0 : 1, error, error is null ? UpdateStage.Completed : failedStage, filesInstalled, applicationStarted);
    }
    private static string GetZip(bool download, string source, Action<UpdateProgress>? progress)
    {
        progress?.Invoke(new(UpdateStage.Downloading));
        string zip = UpdatePaths.Resolve(temporaryFolder, "Update.zip");
        if (!download)
        {
            File.Copy(source, zip);
            long length = new FileInfo(zip).Length;
            progress?.Invoke(new(UpdateStage.Downloading, Completed: length, Total: length));
            return zip;
        }
        using var client = new HttpClient();
        using var response = client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
        using var output = File.Create(zip);
        byte[] buffer = new byte[81920];
        long received = 0;
        long? total = response.Content.Headers.ContentLength;
        var interval = Stopwatch.StartNew();
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.Write(buffer, 0, count);
            received += count;
            if (interval.ElapsedMilliseconds >= 100)
            {
                progress?.Invoke(new(UpdateStage.Downloading, Completed: received, Total: total));
                interval.Restart();
            }
        }
        progress?.Invoke(new(UpdateStage.Downloading, Completed: received, Total: total));
        return zip;
    }

    private static void Update(string zip, string targetFolder, string callingProcess) => Update(zip, targetFolder, callingProcess, null);

    private static void Update(string zip, string targetFolder, string callingProcess, int? callingProcessId)
        => Update(zip, targetFolder, callingProcess, callingProcessId, null);

    private static void Update(string zip, string targetFolder, string callingProcess, int? callingProcessId, Action<UpdateProgress>? progress)
    {
        string installation = UpdatePaths.Root(targetFolder);
        string workspace = UpdatePaths.Root(temporaryFolder);
        string executable = UpdatePaths.RestartExecutable(installation, callingProcess);
        if (!Directory.Exists(installation) || !Directory.Exists(workspace)) throw new DirectoryNotFoundException("Update directories must exist.");
        if (string.Equals(installation, workspace, StringComparison.OrdinalIgnoreCase) ||
            UpdatePaths.IsWithin(installation, workspace) || UpdatePaths.IsWithin(workspace, installation))
            throw new InvalidDataException("The updater workspace must be separate from the installation.");
        if (callingProcessId is <= 0 || callingProcessId == Environment.ProcessId)
            throw new InvalidDataException("Invalid target PID.");
        progress?.Invoke(new(UpdateStage.Extracting));
        string payload = UpdatePaths.Resolve(workspace, "payload");
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                try { UpdatePaths.Resolve(payload, entry.FullName.TrimEnd('/', '\\')); }
                catch (InvalidDataException exception) { throw new IOException("Unsafe path in the update archive.", exception); }
            }
        }
        ZipFile.ExtractToDirectory(zip, payload);
        UpdateData manifest = UpdateData.LoadFromFile(UpdatePaths.Resolve(payload, "UpdateData.json"));
        foreach (string deletion in manifest.FilesToDelete)
            if (string.Equals(UpdatePaths.Resolve(installation, deletion), executable, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The update manifest cannot delete the restart executable.");
        var transaction = new UpdateTransaction(installation, payload, workspace, manifest);
        progress?.Invoke(new(UpdateStage.WaitingForExit, installation));
        WaitForTarget(installation, callingProcess, callingProcessId);
        transaction.Apply(progress);
    }

    private static void WaitForTarget(string installation, string name, int? processId)
    {
        string executable = UpdatePaths.RestartExecutable(installation, name);
        if (processId.HasValue)
        {
            Process target;
            try { target = Process.GetProcessById(processId.Value); }
            catch (ArgumentException) { return; }
            using (target)
            {
                if (target.HasExited) return;
                if (!MatchesExecutable(target, executable))
                {
                    if (target.HasExited) return;
                    throw new InvalidOperationException("The specified PID does not belong to the target installation.");
                }
                WaitForExit(target);
            }
            return;
        }
        Process[] candidates = Process.GetProcessesByName(name);
        try
        {
            foreach (Process candidate in candidates)
                if (MatchesExecutable(candidate, executable)) WaitForExit(candidate);
        }
        finally { foreach (Process candidate in candidates) candidate.Dispose(); }
    }

    private static bool MatchesExecutable(Process process, string expected)
    {
        try
        {
            if (process.HasExited) return false;
            string? file = process.MainModule?.FileName;
            return file is not null && string.Equals(Path.GetFullPath(file), expected, StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException) { return false; }
        catch (Win32Exception exception)
        {
            Console.Error.WriteLine($"Cannot verify process {process.Id}; leaving it untouched: {exception.Message}");
            return false;
        }
    }

    private static void WaitForExit(Process process)
    {
        if (process.Id == Environment.ProcessId) throw new InvalidOperationException("The updater cannot wait for itself.");
        if (!process.WaitForExit(10000))
            throw new TimeoutException($"Process {process.Id} did not exit within 10 seconds; no update files were installed.");
    }

    private static string TemporaryRoot() => UpdatePaths.Root(Path.Combine(Path.GetTempPath(), "AutoActions.Updater"));

    public static string GetTemporaryDirectory()
    {
        string root = TemporaryRoot();
        Directory.CreateDirectory(root);
        string directory = UpdatePaths.Resolve(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        UpdatePaths.NoReparsePoints(directory);
        return directory;
    }
}
