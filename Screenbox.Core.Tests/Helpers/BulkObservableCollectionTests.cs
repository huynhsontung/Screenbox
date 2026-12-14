using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class BulkObservableCollectionTests
{
    [Test]
    public async Task ReplaceAll_ReplacesContentsAndEmitsSingleResetEvent()
    {
        var collection = new BulkObservableCollection<string>();
        collection.Add("old1");
        collection.Add("old2");

        var collectionEvents = new List<NotifyCollectionChangedEventArgs>();
        var propertyNames = new List<string?>();
        collection.CollectionChanged += (_, e) => collectionEvents.Add(e);
        ((INotifyPropertyChanged)collection).PropertyChanged += (_, e) => propertyNames.Add(e.PropertyName);

        collection.ReplaceAll(new[] { "a", "b", "c", "d" });

        await Assert.That(collection.SequenceEqual(new[] { "a", "b", "c", "d" })).IsTrue();
        await Assert.That(collectionEvents.Count).IsEqualTo(1);
        await Assert.That(collectionEvents[0].Action).IsEqualTo(NotifyCollectionChangedAction.Reset);
        await Assert.That(propertyNames).Contains(nameof(BulkObservableCollection<string>.Count));
        await Assert.That(propertyNames).Contains("Item[]");
    }

    [Test]
    public async Task ReplaceAll_WhenSameInstance_IsNoOp()
    {
        var collection = new BulkObservableCollection<string>();
        collection.Add("a");
        collection.Add("b");

        int eventCount = 0;
        collection.CollectionChanged += (_, _) => eventCount++;

        collection.ReplaceAll(collection);

        await Assert.That(collection.SequenceEqual(new[] { "a", "b" })).IsTrue();
        await Assert.That(eventCount).IsEqualTo(0);
    }

    [Test]
    public async Task ReplaceAll_WhenEnumerableOverSelf_SnapshotsBeforeClearing()
    {
        var collection = new BulkObservableCollection<int>();
        collection.Add(1);
        collection.Add(2);
        collection.Add(3);
        collection.Add(4);

        collection.ReplaceAll(collection.Where(x => x % 2 == 0));

        await Assert.That(collection.SequenceEqual(new[] { 2, 4 })).IsTrue();
    }

    [Test]
    public async Task ReplaceAll_WhenReadOnlyWrapperOverSelf_PreservesItems()
    {
        var collection = new BulkObservableCollection<string>();
        collection.Add("a");
        collection.Add("b");
        var wrapper = new ReadOnlyObservableCollection<string>(collection);

        collection.ReplaceAll(wrapper);

        await Assert.That(collection.SequenceEqual(new[] { "a", "b" })).IsTrue();
    }
}
