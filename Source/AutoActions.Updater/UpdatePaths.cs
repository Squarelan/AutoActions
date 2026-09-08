#nullable enable
using System;
using System.Collections.Generic;
using System.IO;

namespace AutoActions.Updater;

internal static class UpdatePaths
{
    internal static string Root(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new InvalidDataException("An absolute directory is required.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full)!), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A filesystem root cannot be an update directory.");
        NoReparsePoints(full);
        return full;
    }

    internal static bool IsWithin(string root, string candidate) => candidate.StartsWith(
        Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static string Resolve(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':'))
            throw new InvalidDataException($"Invalid update path: {relative}");
        string[] parts = relative.Replace('\\', '/').Split('/');
        foreach (string part in parts)
        {
            if (part.Length == 0 || part is "." or ".." || part.EndsWith(' ') || part.EndsWith('.') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || IsDeviceName(part))
                throw new InvalidDataException($"Invalid update path: {relative}");
        }
        string full = Path.GetFullPath(Path.Combine(root, Path.Combine(parts)));
        if (!IsWithin(root, full)) throw new InvalidDataException("Update path escaped its directory.");
        NoReparsePoints(full);
        return full;
    }

    internal static string RestartExecutable(string root, string processName)
    {
        if (string.IsNullOrWhiteSpace(processName) || processName.IndexOfAny(['/', '\\']) >= 0)
            throw new InvalidDataException("The restart process must be a filename, not a path.");
        Resolve(root, processName);
        return Resolve(root, processName + ".exe");
    }

    private static bool IsDeviceName(string part)
    {
        string name = part.Split('.')[0].ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            (name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal)) &&
             "123456789¹²³".Contains(name[3]));
    }

    internal static void NoReparsePoints(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Update paths must not traverse a link or junction: {current}");
        }
    }

    internal static IEnumerable<string> Files(string directory)
    {
        var pending = new Stack<string>();
        pending.Push(directory);
        while (pending.Count != 0)
        {
            string current = pending.Pop();
            NoReparsePoints(current);
            foreach (string entry in Directory.EnumerateFileSystemEntries(current))
            {
                NoReparsePoints(entry);
                if (Directory.Exists(entry)) pending.Push(entry);
                else yield return entry;
            }
        }
    }

    internal static void DeleteOwnedWorkspace(string expectedRoot, string ownedDirectory)
    {
        string root = Root(expectedRoot);
        string target = Root(ownedDirectory);
        if (!IsWithin(root, target) || !string.Equals(Path.GetDirectoryName(target), root, StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(Path.GetFileName(target), "N", out _))
            throw new InvalidDataException("Refusing to clean a directory not owned by this updater.");
        if (!Directory.Exists(target)) return;
        foreach (string file in Files(target)) NoReparsePoints(file);
        Directory.Delete(target, recursive: true);
    }
}
