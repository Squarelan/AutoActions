// Vendored: the two observable collection flavors from CodectoryCore.UI.Wpf.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Data;

namespace CodectoryCore.UI.Wpf
{
    /// <summary>
    /// ObservableCollection that marshals mutations to the UI dispatcher, so
    /// background threads (watcher, audio device polling) can add/remove items
    /// without cross-thread CollectionView exceptions.
    /// </summary>
    public class DispatchingObservableCollection<T> : ObservableCollection<T>
    {
        private void Dispatch(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                    return;
                try { dispatcher.Invoke(action); }
                catch (System.Threading.Tasks.TaskCanceledException) { }
            }
            else
            {
                action();
            }
        }

        private TResult Dispatch<TResult>(Func<TResult> func)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                    return default;
                try { return dispatcher.Invoke(func); }
                catch (System.Threading.Tasks.TaskCanceledException) { return default; }
            }
            return func();
        }

        public new void Add(T item) => Dispatch(() => base.Add(item));

        public new bool Remove(T item) => Dispatch(() => base.Remove(item));

        protected override void InsertItem(int index, T item)
            => Dispatch(() => base.InsertItem(Math.Clamp(index, 0, Count), item));

        protected override void RemoveItem(int index)
            => Dispatch(() => { if (index >= 0 && index < Count) base.RemoveItem(index); });

        protected override void SetItem(int index, T item)
            => Dispatch(() => { if (index >= 0 && index < Count) base.SetItem(index, item); });

        protected override void MoveItem(int oldIndex, int newIndex)
            => Dispatch(() =>
            {
                if (oldIndex >= 0 && oldIndex < Count && newIndex >= 0 && newIndex < Count)
                    base.MoveItem(oldIndex, newIndex);
            });

        protected override void ClearItems()
            => Dispatch(() => base.ClearItems());
    }

    /// <summary>
    /// ObservableCollection with in-place sorting (Entries.Sort(x => x.Date, ...)).
    /// </summary>
    public class SortableObservableCollection<T> : ObservableCollection<T>
    {
        public SortableObservableCollection() { }

        public SortableObservableCollection(IEnumerable<T> items) : base(items) { }

        public void Sort<TKey>(Func<T, TKey> keySelector, ListSortDirection direction)
        {
            var sorted = direction == ListSortDirection.Ascending
                ? this.OrderBy(keySelector).ToList()
                : this.OrderByDescending(keySelector).ToList();

            for (int i = 0; i < sorted.Count; i++)
            {
                if (!Equals(this[i], sorted[i]))
                    this[i] = sorted[i];
            }
        }
    }
}
