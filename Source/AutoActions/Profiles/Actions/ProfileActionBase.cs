using CodectoryCore.Logging;
using CodectoryCore.UI.Wpf;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Schema;
using System.Xml.Serialization;

namespace AutoActions.Profiles.Actions
{
    [JsonObject(MemberSerialization.OptIn)]
    public abstract class ProfileActionBase : BaseViewModel, IProfileAction
    {
        public EventHandler<LogEntry> NewLog { get; set; }
        public abstract string ActionDescription { get; }
        public abstract string ActionTypeName { get; }
        public abstract bool CanSave { get; }
        public abstract string CannotSaveMessage { get; }
        public abstract ActionEndResult RunAction(ApplicationChangedType applicationChangedType);

        public virtual ActionEndResult RunAction(ApplicationChangedType applicationChangedType, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return RunAction(applicationChangedType);
        }

        public ProfileActionBase()
        {
            PropertyChanged += ProfileActionBase_PropertyChanged;
        }

        private void ProfileActionBase_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ActionDescription) || e.PropertyName == nameof(CanSave)
                || e.PropertyName == nameof(CannotSaveMessage)) return;
            OnPropertyChanged(nameof(ActionDescription));
            OnPropertyChanged(nameof(CanSave));
            OnPropertyChanged(nameof(CannotSaveMessage));
        }

        protected void CallNewLog(LogEntry entry)
        {
            var handlers = NewLog?.GetInvocationList();
            if (handlers == null)
                return;

            foreach (EventHandler<LogEntry> handler in handlers)
            {
                try
                {
                    // Delegate.BeginInvoke was removed from modern .NET. Keep the
                    // original fire-and-forget behavior without blocking actions.
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try
                        {
                            handler(this, entry);
                        }
                        catch
                        {
                            // Logging subscribers are best-effort and must never
                            // prevent the actual profile action from running.
                        }
                    });
                }
                catch
                {
                    // A saturated/closing thread pool must not fail an action.
                }
            }
        }

    }
}
