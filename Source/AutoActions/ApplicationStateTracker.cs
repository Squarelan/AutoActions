using System;
using System.Collections.Generic;
using System.IO;

namespace AutoActions
{
    internal static class ApplicationStateTracker
    {
        internal static (ApplicationState State, List<ApplicationChangedType> Events) Evaluate(
            ApplicationItem application, ApplicationState previous,
            IReadOnlyList<(int Id, string Name)> processes, int foreground)
        {
            var expanded = new (int Id, string Name, string ExecutablePath)[processes.Count];
            for (int i = 0; i < processes.Count; i++)
                expanded[i] = (processes[i].Id, processes[i].Name, null);
            return Evaluate(application, previous, expanded, foreground);
        }

        internal static (ApplicationState State, List<ApplicationChangedType> Events) Evaluate(
            ApplicationItem application, ApplicationState previous,
            IReadOnlyList<(int Id, string Name, string ExecutablePath)> processes, int foreground)
        {
            string expectedPath = GetComparableExecutablePath(application);
            bool running = false, focused = false;
            foreach (var process in processes)
            {
                if (MatchesProcess(application, expectedPath, process))
                {
                    running = true;
                    focused |= process.Id == foreground;
                }
            }
            var state = focused ? ApplicationState.Focused : running ? ApplicationState.Running : ApplicationState.None;
            var events = new List<ApplicationChangedType>();
            if (previous == ApplicationState.None && state != ApplicationState.None)
                events.Add(ApplicationChangedType.Started);
            if (previous != ApplicationState.Focused && state == ApplicationState.Focused)
                events.Add(ApplicationChangedType.GotFocus);
            if (previous == ApplicationState.Focused && state == ApplicationState.Running)
                events.Add(ApplicationChangedType.LostFocus);
            if (previous != ApplicationState.None && state == ApplicationState.None)
                events.Add(ApplicationChangedType.Closed);
            return (state, events);
        }

        internal static string GetComparableExecutablePath(ApplicationItem application)
        {
            if (application == null || application.IsUWPWepApp)
                return null;
            return NormalizeExecutablePath(application.ApplicationFilePath);
        }

        internal static string NormalizeExecutablePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            try
            {
                if (!Path.IsPathRooted(path))
                    return null;
                string extension = Path.GetExtension(path);
                if (!string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(extension, ".com", StringComparison.OrdinalIgnoreCase))
                    return null;
                return Path.GetFullPath(path);
            }
            catch
            {
                return null;
            }
        }

        internal static bool MatchesProcess(ApplicationItem application, string expectedPath,
            (int Id, string Name, string ExecutablePath) process)
        {
            if (application == null)
                return false;

            if (application.IsUWP && !string.IsNullOrEmpty(application.UWPIdentity)
                && process.Name?.Contains(application.UWPIdentity, StringComparison.OrdinalIgnoreCase) == true)
                return true;

            if (!string.Equals(application.ApplicationName, process.Name, StringComparison.OrdinalIgnoreCase))
                return false;

            // When both the configured application and the live process have known executable
            // paths, require an exact path match so identically named executables in different
            // directories (e.g. Launcher.exe / Game.exe / Shipping.exe) never cross-trigger.
            if (!string.IsNullOrEmpty(expectedPath) && !string.IsNullOrEmpty(process.ExecutablePath))
            {
                string actualPath = NormalizeExecutablePath(process.ExecutablePath);
                if (!string.IsNullOrEmpty(actualPath))
                    return string.Equals(expectedPath, actualPath, StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }
    }
}
