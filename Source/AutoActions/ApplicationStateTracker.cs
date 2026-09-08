using System;
using System.Collections.Generic;

namespace AutoActions
{
    internal static class ApplicationStateTracker
    {
        internal static (ApplicationState State, List<ApplicationChangedType> Events) Evaluate(
            ApplicationItem application, ApplicationState previous,
            IReadOnlyList<(int Id, string Name)> processes, int foreground)
        {
            bool running = false, focused = false;
            foreach (var process in processes)
            {
                if (string.Equals(application.ApplicationName, process.Name, StringComparison.OrdinalIgnoreCase)
                    || (application.IsUWP && !string.IsNullOrEmpty(application.UWPIdentity)
                        && process.Name?.Contains(application.UWPIdentity) == true))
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
    }
}
