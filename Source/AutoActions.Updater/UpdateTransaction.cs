#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AutoActions.Updater;

internal sealed class UpdateTransaction
{
    private readonly string root;
    private readonly string backupRoot;
    private readonly List<(string Target, string? Source)> changes = new();

    internal UpdateTransaction(string installation, string payload, string workspace, UpdateData manifest)
    {
        root = UpdatePaths.Root(installation);
        backupRoot = UpdatePaths.Resolve(workspace, "rollback");
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string manifestFile = UpdatePaths.Resolve(payload, "UpdateData.json");
        foreach (string source in UpdatePaths.Files(payload).OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(source, manifestFile, StringComparison.OrdinalIgnoreCase)) continue;
            Add(UpdatePaths.Resolve(root, Path.GetRelativePath(payload, source)), source);
        }
        foreach (string file in manifest.FilesToDelete) Add(UpdatePaths.Resolve(root, file), null);

        void Add(string target, string? source)
        {
            if (Directory.Exists(target)) throw new InvalidDataException($"Expected a file, not a directory: {target}");
            if (!targets.Add(target)) throw new InvalidDataException($"Conflicting update operations: {target}");
            changes.Add((target, source));
        }
    }

    internal void Apply() => Apply(null);

    internal void Apply(Action<UpdateProgress>? progress)
    {
        var backups = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        progress?.Invoke(new(UpdateStage.BackingUp, Completed: 0, Total: changes.Count));
        int backedUp = 0;
        Directory.CreateDirectory(backupRoot);
        foreach (var change in changes)
        {
            UpdatePaths.NoReparsePointsWithin(root, change.Target);
            string? backup = null;
            if (File.Exists(change.Target))
            {
                backup = UpdatePaths.Resolve(backupRoot, Path.GetRelativePath(root, change.Target));
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                File.Copy(change.Target, backup);
                UpdatePaths.ClearReadOnly(backup);
            }
            backups.Add(change.Target, backup);
            progress?.Invoke(new(UpdateStage.BackingUp, Path.GetRelativePath(root, change.Target), ++backedUp, changes.Count));
        }

        var applied = new List<string>(changes.Count);
        var createdDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int installed = 0, cleaned = 0;
        int installCount = changes.Count(change => change.Source is not null);
        int cleanupCount = changes.Count - installCount;
        try
        {
            foreach (var change in changes)
            {
                UpdatePaths.NoReparsePointsWithin(root, change.Target);
                UpdateStage stage = change.Source is null ? UpdateStage.CleaningLegacy : UpdateStage.Installing;
                progress?.Invoke(new(stage, Path.GetRelativePath(root, change.Target), change.Source is null ? cleaned : installed, change.Source is null ? cleanupCount : installCount));
                if (change.Source is not null)
                {
                    CreateParents(change.Target, createdDirectories);
                    ReplaceFile(change.Source, change.Target);
                    applied.Add(change.Target);
                }
                else if (File.Exists(change.Target))
                {
                    UpdatePaths.ClearReadOnly(change.Target);
                    File.Delete(change.Target);
                    applied.Add(change.Target);
                }
                if (change.Source is null) cleaned++; else installed++;
                progress?.Invoke(new(stage, Path.GetRelativePath(root, change.Target), change.Source is null ? cleaned : installed, change.Source is null ? cleanupCount : installCount));
            }
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            for (int index = applied.Count - 1; index >= 0; index--)
            {
                string target = applied[index];
                try
                {
                    UpdatePaths.NoReparsePointsWithin(root, target);
                    if (backups[target] is string backup)
                    {
                        CreateParents(target, createdDirectories);
                        ReplaceFile(backup, target);
                    }
                    else if (File.Exists(target))
                    {
                        UpdatePaths.ClearReadOnly(target);
                        File.Delete(target);
                    }
                }
                catch (Exception rollbackFailure)
                {
                    errors.Add(new IOException($"Could not restore {target}", rollbackFailure));
                }
            }
            foreach (string directory in createdDirectories.OrderByDescending(value => value.Length))
            {
                try
                {
                    UpdatePaths.NoReparsePointsWithin(root, directory);
                    if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                        Directory.Delete(directory, recursive: false);
                }
                catch (Exception cleanupFailure) { errors.Add(cleanupFailure); }
            }
            if (errors.Count > 1) throw new UpdateRollbackException(backupRoot, errors);
            throw;
        }
    }

    private void CreateParents(string target, HashSet<string> created)
    {
        string parent = Path.GetDirectoryName(target)!;
        for (string? current = parent; current is not null && !Directory.Exists(current); current = Path.GetDirectoryName(current))
        {
            if (!UpdatePaths.IsWithin(root, current)) throw new InvalidDataException("Parent directory escaped the installation.");
            created.Add(current);
        }
        UpdatePaths.NoReparsePointsWithin(root, parent);
        Directory.CreateDirectory(parent);
        UpdatePaths.NoReparsePointsWithin(root, parent);
    }

    private void ReplaceFile(string source, string target)
    {
        string sibling = Path.Combine(Path.GetDirectoryName(target)!, ".AutoActions-" + Guid.NewGuid().ToString("N") + ".tmp");
        string staged = UpdatePaths.Resolve(root, Path.GetRelativePath(root, sibling));
        try
        {
            UpdatePaths.NoReparsePoints(source);
            File.Copy(source, staged);
            UpdatePaths.ClearReadOnly(staged);
            UpdatePaths.NoReparsePointsWithin(root, target);
            if (File.Exists(target))
                UpdatePaths.ClearReadOnly(target);
            // The staging file is on the destination volume; a failed rename leaves the old file intact.
            File.Move(staged, target, overwrite: true);
        }
        finally
        {
            try
            {
                UpdatePaths.NoReparsePointsWithin(root, staged);
                if (File.Exists(staged))
                {
                    UpdatePaths.ClearReadOnly(staged);
                    File.Delete(staged);
                }
            }
            catch
            {
                // Best-effort staging cleanup must never mask the primary update/rollback exception.
            }
        }
    }
}

internal sealed class UpdateRollbackException : IOException
{
    internal UpdateRollbackException(string recoveryDirectory, IEnumerable<Exception> errors)
        : base($"Update rollback was incomplete. Recovery files were retained in {recoveryDirectory}", new AggregateException(errors)) { }
}
