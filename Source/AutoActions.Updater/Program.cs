#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AutoActions.Updater;

internal static class Program
{
    private const long MaxDownloadBytes = 512L * 1024 * 1024;
    private const long MaxExtractedBytes = 1024L * 1024 * 1024;
    private const int MaxArchiveEntries = 10000;
    private const int MaxRedirects = 5;
    private static readonly TimeSpan ReadIdleTimeout = TimeSpan.FromSeconds(60);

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
    internal static Uri ValidateDownloadUri(string source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out Uri? uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Update download URL must use HTTPS.");

        string host = uri.IdnHost;
        bool trustedHost = string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        if (!trustedHost)
            throw new InvalidDataException($"Update download host '{host}' is not trusted.");

        return uri;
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

        Uri currentUri = ValidateDownloadUri(source);
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(30)
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AutoActions-Updater/1.0");

        HttpResponseMessage? response = null;
        try
        {
            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                using var connectCts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                response = client.GetAsync(currentUri, HttpCompletionOption.ResponseHeadersRead, connectCts.Token)
                    .GetAwaiter().GetResult();

                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found
                    or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    Uri? location = response.Headers.Location;
                    response.Dispose();
                    response = null;
                    if (location is null)
                        throw new HttpRequestException("Redirect response did not include a Location header.");
                    Uri nextUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
                    currentUri = ValidateDownloadUri(nextUri.AbsoluteUri);
                    if (hop == MaxRedirects)
                        throw new HttpRequestException("Too many redirects while downloading update.");
                    continue;
                }
                break;
            }

            if (response is null)
                throw new HttpRequestException("No HTTP response received while downloading update.");

            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            if (total is > MaxDownloadBytes)
                throw new InvalidDataException($"Update package exceeds the maximum allowed size of {MaxDownloadBytes} bytes.");

            using var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
            using var output = File.Create(zip);
            byte[] buffer = new byte[81920];
            long received = 0;
            var interval = Stopwatch.StartNew();
            while (true)
            {
                using var readCts = new CancellationTokenSource(ReadIdleTimeout);
                int count = input.ReadAsync(buffer.AsMemory(0, buffer.Length), readCts.Token).AsTask().GetAwaiter().GetResult();
                if (count <= 0)
                    break;
                received += count;
                if (received > MaxDownloadBytes)
                    throw new InvalidDataException($"Update package exceeded the maximum allowed size of {MaxDownloadBytes} bytes.");
                output.Write(buffer, 0, count);
                if (interval.ElapsedMilliseconds >= 100)
                {
                    progress?.Invoke(new(UpdateStage.Downloading, Completed: received, Total: total));
                    interval.Restart();
                }
            }
            progress?.Invoke(new(UpdateStage.Downloading, Completed: received, Total: total));
            return zip;
        }
        finally
        {
            response?.Dispose();
        }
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
        Directory.CreateDirectory(payload);
        ExtractValidatedArchive(zip, payload);
        UpdateData manifest = UpdateData.LoadFromFile(UpdatePaths.Resolve(payload, "UpdateData.json"));
        foreach (string deletion in manifest.FilesToDelete)
            if (string.Equals(UpdatePaths.Resolve(installation, deletion), executable, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The update manifest cannot delete the restart executable.");
        var transaction = new UpdateTransaction(installation, payload, workspace, manifest);
        progress?.Invoke(new(UpdateStage.WaitingForExit, installation));
        WaitForTarget(installation, callingProcess, callingProcessId);
        transaction.Apply(progress);
    }

    private static void ExtractValidatedArchive(string zip, string payload)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);
        if (archive.Entries.Count > MaxArchiveEntries)
            throw new IOException($"Update archive contains too many entries ({archive.Entries.Count}).");

        long totalBytes = 0;
        var resolvedEntries = new (ZipArchiveEntry Entry, string Destination, bool IsDirectory)[archive.Entries.Count];
        for (int i = 0; i < archive.Entries.Count; i++)
        {
            ZipArchiveEntry entry = archive.Entries[i];
            bool isDirectory = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            string trimmed = entry.FullName.TrimEnd('/', '\\');
            string destination;
            try
            {
                destination = string.IsNullOrEmpty(trimmed) ? payload : UpdatePaths.Resolve(payload, trimmed);
            }
            catch (InvalidDataException exception)
            {
                throw new IOException("Unsafe path in the update archive.", exception);
            }
            if (!isDirectory)
            {
                if (entry.Length < 0 || entry.Length > MaxExtractedBytes - totalBytes)
                    throw new IOException("Update archive exceeds the maximum allowed uncompressed size.");
                totalBytes += entry.Length;
            }
            resolvedEntries[i] = (entry, destination, isDirectory);
        }

        long writtenBytes = 0;
        byte[] buffer = new byte[81920];
        foreach (var (entry, destination, isDirectory) in resolvedEntries)
        {
            if (isDirectory)
            {
                Directory.CreateDirectory(destination);
                continue;
            }
            string? parent = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);
            using Stream input = entry.Open();
            using FileStream output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                writtenBytes += read;
                if (writtenBytes > MaxExtractedBytes)
                    throw new IOException("Update archive exceeded the maximum allowed uncompressed size during extraction.");
                output.Write(buffer, 0, read);
            }
        }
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
                    // Handle PID reuse if the original process exited while downloading/extracting:
                    // only fail if another instance of the target installation is still running.
                    if (AnyRunningForExecutable(name, executable))
                        throw new InvalidOperationException("The specified PID does not belong to the target installation.");
                    return;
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

    private static bool AnyRunningForExecutable(string name, string executable)
    {
        Process[] candidates = Process.GetProcessesByName(name);
        try
        {
            foreach (Process candidate in candidates)
                if (MatchesExecutable(candidate, executable)) return true;
            return false;
        }
        finally { foreach (Process candidate in candidates) candidate.Dispose(); }
    }

    private static bool MatchesExecutable(Process process, string expected)
    {
        try
        {
            if (process.HasExited) return false;
            string? file = QueryProcessImagePath(process.Id) ?? process.MainModule?.FileName;
            return file is not null && string.Equals(Path.GetFullPath(file), expected, StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException) { return false; }
        catch (Win32Exception exception)
        {
            Console.Error.WriteLine($"Cannot verify process {process.Id}; leaving it untouched: {exception.Message}");
            return false;
        }
    }

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref int lpdwSize);

    private static string? QueryProcessImagePath(int processId)
    {
        if (processId <= 0) return null;
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (handle == IntPtr.Zero) return null;
        try
        {
            int capacity = 1024;
            var buffer = new StringBuilder(capacity);
            return QueryFullProcessImageName(handle, 0, buffer, ref capacity) && capacity > 0
                ? buffer.ToString(0, capacity)
                : null;
        }
        finally { CloseHandle(handle); }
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
