using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Screenbox.Core.Helpers;

/// <summary>
/// An <see cref="ObservableCollection{T}"/> that supports replacing its contents
/// with a single <see cref="NotifyCollectionChangedAction.Reset"/> notification
/// instead of emitting per-item add/remove events.
/// </summary>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    private const string IndexerName = "Item[]";

    /// <summary>
    /// Replaces all items in the collection with <paramref name="items"/> and raises
    /// a single <see cref="NotifyCollectionChangedAction.Reset"/> notification.
    /// </summary>
    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (ReferenceEquals(items, this) || ReferenceEquals(items, Items))
        {
            return;
        }

        CheckReentrancy();

        // Snapshot anything other than concrete non-wrapping collections (List<T>, T[], HashSet<T>)
        // so wrappers over this collection (e.g. ReadOnlyObservableCollection<T>) or lazy queries
        // are not emptied when clearing the backing list.
        IEnumerable<T> source = items is List<T> or T[] or HashSet<T>
            ? items
            : new List<T>(items);
        if (Items is List<T> backingList)
        {
            backingList.Clear();
            backingList.AddRange(source);
        }
        else
        {
            Items.Clear();
            foreach (T item in source)
            {
                Items.Add(item);
            }
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs(IndexerName));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
