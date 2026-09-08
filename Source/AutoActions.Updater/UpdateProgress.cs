#nullable enable
using System;

namespace AutoActions.Updater;

internal enum UpdateStage
{
    Preparing, Downloading, Extracting, WaitingForExit, BackingUp, Installing,
    CleaningLegacy, Restarting, CleaningTemporary, Completed, Failed
}

internal sealed record UpdateProgress(UpdateStage Stage, string? Item = null, long Completed = 0, long? Total = null);

internal sealed record UpdateResult(int ExitCode, Exception? Error, UpdateStage Stage, bool FilesInstalled, bool ApplicationStarted);
