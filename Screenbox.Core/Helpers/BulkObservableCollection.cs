using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Screenbox.Core.Helpers;

/// <summary>
/// An <see cref="ObservableCollection{T}"/> that supports bulk mutations and deferred notifications,
/// emitting a single <see cref="NotifyCollectionChangedAction.Reset"/> notification instead of
/// per-item add/remove events.
/// </summary>
public partial class BulkObservableCollection<T> : ObservableCollection<T>
{
    private static readonly PropertyChangedEventArgs CountChangedEventArgs = new(nameof(Count));
    private static readonly PropertyChangedEventArgs IndexerChangedEventArgs = new("Item[]");
    private static readonly NotifyCollectionChangedEventArgs ResetEventArgs = new(NotifyCollectionChangedAction.Reset);

    private int _deferCount;
    private bool _hasDeferredChanges;

    public BulkObservableCollection()
    {
    }

    public BulkObservableCollection(IEnumerable<T> collection) : base(collection)
    {
    }

    public BulkObservableCollection(List<T> list) : base(list)
    {
    }

    /// <summary>
    /// Temporarily suppresses collection and property change notifications until the returned
    /// handle is disposed. If any mutation occurred while deferred, a single
    /// <see cref="NotifyCollectionChangedAction.Reset"/> notification is raised on disposal.
    /// </summary>
    public IDisposable DeferNotifications()
    {
        _deferCount++;
        return new DeferredNotificationScope(this);
    }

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

        ICollection<T> source = MaterializeIfNeeded(items);
        if (Items is List<T> backingList)
        {
            backingList.Clear();
            backingList.EnsureCapacity(source.Count);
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

        NotifyReset();
    }

    /// <summary>
    /// Appends all elements from <paramref name="items"/> to the end of the collection.
    /// Emits a single <see cref="NotifyCollectionChangedAction.Add"/> when adding one item
    /// outside a deferred scope, or a single <see cref="NotifyCollectionChangedAction.Reset"/>
    /// when adding multiple items.
    /// </summary>
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        ICollection<T> source = ReferenceEquals(items, this) || ReferenceEquals(items, Items)
            ? new List<T>(Items)
            : MaterializeIfNeeded(items);

        if (source.Count == 0)
        {
            return;
        }

        if (source.Count == 1 && _deferCount == 0)
        {
            foreach (T single in source)
            {
                Add(single);
            }

            return;
        }

        CheckReentrancy();

        if (Items is List<T> backingList)
        {
            backingList.EnsureCapacity(backingList.Count + source.Count);
            backingList.AddRange(source);
        }
        else
        {
            foreach (T item in source)
            {
                Items.Add(item);
            }
        }

        NotifyReset();
    }

    /// <summary>
    /// Removes all occurrences of elements in <paramref name="items"/> from the collection
    /// and raises a single <see cref="NotifyCollectionChangedAction.Reset"/> notification
    /// if any items were removed.
    /// </summary>
    public void RemoveRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        ICollection<T> source = ReferenceEquals(items, this) || ReferenceEquals(items, Items)
            ? new List<T>(Items)
            : MaterializeIfNeeded(items);

        if (source.Count == 0 || Items.Count == 0)
        {
            return;
        }

        CheckReentrancy();

        var removeSet = new HashSet<T>(source);
        bool removedAny;
        if (Items is List<T> backingList)
        {
            removedAny = backingList.RemoveAll(removeSet.Contains) > 0;
        }
        else
        {
            removedAny = false;
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                if (removeSet.Contains(Items[i]))
                {
                    Items.RemoveAt(i);
                    removedAny = true;
                }
            }
        }

        if (removedAny)
        {
            NotifyReset();
        }
    }

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (_deferCount > 0)
        {
            _hasDeferredChanges = true;
            return;
        }

        base.OnCollectionChanged(e);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (_deferCount > 0)
        {
            return;
        }

        base.OnPropertyChanged(e);
    }

    private void NotifyReset()
    {
        if (_deferCount > 0)
        {
            _hasDeferredChanges = true;
            return;
        }

        base.OnPropertyChanged(CountChangedEventArgs);
        base.OnPropertyChanged(IndexerChangedEventArgs);
        base.OnCollectionChanged(ResetEventArgs);
    }

    private void EndDefer()
    {
        if (_deferCount == 0)
        {
            return;
        }

        _deferCount--;
        if (_deferCount == 0 && _hasDeferredChanges)
        {
            _hasDeferredChanges = false;
            NotifyReset();
        }
    }

    private static ICollection<T> MaterializeIfNeeded(IEnumerable<T> items)
    {
        // Snapshot anything other than concrete non-wrapping collections (List<T>, T[], HashSet<T>)
        // so wrappers over this collection (e.g. ReadOnlyObservableCollection<T>) or lazy queries
        // are not emptied or invalidated while mutating the backing list.
        return items is List<T> or T[] or HashSet<T>
            ? (ICollection<T>)items
            : new List<T>(items);
    }

    private sealed partial class DeferredNotificationScope : IDisposable
    {
        private BulkObservableCollection<T>? _owner;

        public DeferredNotificationScope(BulkObservableCollection<T> owner)
        {
            _owner = owner;
        }

        public void Dispose()
        {
            BulkObservableCollection<T>? owner = _owner;
            if (owner is null)
            {
                return;
            }

            _owner = null;
            owner.EndDefer();
        }
    }
}
