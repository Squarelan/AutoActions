using CodectoryCore;
using CodectoryCore.Logging;
using CodectoryCore.UI.Wpf;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AutoActions.Info
{
    public class LogsStorage : DialogViewModelBase
    {
        private const int MaxEntries = 2000;
        SortableObservableCollection<LogEntry> _entries = new SortableObservableCollection<LogEntry>();

        public SortableObservableCollection<LogEntry> Entries
        {
            get => _entries;
            private set { _entries = value; OnPropertyChanged(); }
        }

        readonly object _lockLogs = new object();

        public LogsStorage()
        {
            Globals.Logs.NewLog += Logs_NewLog;
        }

        private void Logs_NewLog(object sender, LogEntry e)
        {
            if (e == null)
                return;
            lock (_lockLogs)
            {
                if (Entries.Count == 0 || Entries[Entries.Count - 1].Date <= e.Date)
                {
                    Entries.Add(e);
                }
                else
                {
                    int insertIndex = Entries.Count - 1;
                    while (insertIndex > 0 && Entries[insertIndex - 1].Date > e.Date)
                        insertIndex--;
                    Entries.Insert(insertIndex, e);
                }

                while (Entries.Count > MaxEntries)
                    Entries.RemoveAt(0);
            }
        }

    }
}
