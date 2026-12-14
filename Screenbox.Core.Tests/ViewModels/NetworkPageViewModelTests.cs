using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class NetworkPageViewModelTests
{
    private static (
        NetworkPageViewModel ViewModel,
        StubNetworkSourceService NetworkSourceService,
        PlayerContext PlayerContext,
        StrongReferenceMessenger Messenger) CreateViewModel()
    {
        var messenger = new StrongReferenceMessenger();
        var networkSourceService = new StubNetworkSourceService(messenger);
        var playerContext = new PlayerContext();
        var mediaFactory = new MediaViewModelFactory(
            new MediaSourceFactory(new RecordingFilesService()),
            new LibraryContext());
        var vm = new NetworkPageViewModel(
            networkSourceService,
            playerContext,
            mediaFactory,
            NullLogger<NetworkPageViewModel>.Instance,
            messenger);
        return (vm, networkSourceService, playerContext, messenger);
    }

    [Test]
    public async Task OnNavigatedTo_NullPreservesAndEmptyFolderListClearsBreadcrumbsSafely()
    {
        (NetworkPageViewModel vm, _, _, _) = CreateViewModel();

        try
        {
            vm.Breadcrumbs = (string[])["Stale"];
            vm.TitleText = "Stale";
            vm.OnNavigatedTo(null);
            await Assert.That(vm.Breadcrumbs).HasSingleItem();
            await Assert.That(vm.TitleText).IsEqualTo("Stale");

            vm.OnNavigatedTo(new NavigationMetadata(typeof(NetworkPageViewModel), null));
            await Assert.That(vm.Breadcrumbs).HasSingleItem();
            await Assert.That(vm.TitleText).IsEqualTo("Stale");

            vm.OnNavigatedTo(Array.Empty<StorageFolder>());
            await Assert.That(vm.Breadcrumbs).IsEmpty();
            await Assert.That(vm.TitleText).IsEqualTo(string.Empty);

            vm.Breadcrumbs = (string[])["StaleAgain"];
            vm.TitleText = "StaleAgain";
            vm.OnNavigatedTo(new NavigationMetadata(typeof(NetworkPageViewModel), Array.Empty<StorageFolder>()));
            await Assert.That(vm.Breadcrumbs).IsEmpty();
            await Assert.That(vm.TitleText).IsEqualTo(string.Empty);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task OnNavigatedTo_FolderList_UpdatesBreadcrumbsAndTitleText()
    {
        (NetworkPageViewModel vm, _, _, _) = CreateViewModel();

        using var fixture = new TestDirectoryFixture();
        string rootPath = Path.Combine(fixture.DirectoryPath, "NAS");
        string subPath = Path.Combine(rootPath, "Movies");
        Directory.CreateDirectory(subPath);

        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(rootPath);
        StorageFolder subFolder = await StorageFolder.GetFolderFromPathAsync(subPath);

        try
        {
            vm.OnNavigatedTo((StorageFolder[])[rootFolder, subFolder]);

            await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
            await Assert.That(vm.Breadcrumbs[0]).IsEqualTo(rootFolder.DisplayName);
            await Assert.That(vm.Breadcrumbs[1]).IsEqualTo(subFolder.DisplayName);
            await Assert.That(vm.TitleText).IsEqualTo(subFolder.DisplayName);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task OnNavigatedTo_NavigationMetadataWithFolderList_UpdatesBreadcrumbsAndTitleText()
    {
        (NetworkPageViewModel vm, _, _, _) = CreateViewModel();

        using var fixture = new TestDirectoryFixture();
        string rootPath = Path.Combine(fixture.DirectoryPath, "MediaServer");
        string subPath = Path.Combine(rootPath, "4K");
        Directory.CreateDirectory(subPath);

        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(rootPath);
        StorageFolder subFolder = await StorageFolder.GetFolderFromPathAsync(subPath);

        try
        {
            IReadOnlyList<StorageFolder> folders = (StorageFolder[])[rootFolder, subFolder];
            vm.OnNavigatedTo(new NavigationMetadata(typeof(NetworkPageViewModel), folders));

            await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
            await Assert.That(vm.Breadcrumbs[0]).IsEqualTo(rootFolder.DisplayName);
            await Assert.That(vm.Breadcrumbs[1]).IsEqualTo(subFolder.DisplayName);
            await Assert.That(vm.TitleText).IsEqualTo(subFolder.DisplayName);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task LoadHub_BrowseAndNavigateBreadcrumbs_ManagesStateAndPlayback()
    {
        (NetworkPageViewModel vm, StubNetworkSourceService service, _, StrongReferenceMessenger messenger) = CreateViewModel();

        NetworkSource saved = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas1",
            "Media NAS",
            NetworkProtocol.Smb,
            "192.168.1.50",
            "movies",
            null,
            null,
            null,
            IsPinned: true));

        service.DiscoveredServers =
        [
            new BrowseEntry(
                "Living Room DLNA",
                "DLNA",
                BrowseEntryKind.Server,
                NetworkProtocol.Upnp,
                new Uri("http://192.168.1.60:8200/"),
                null,
                null,
                null,
                MediaPlaybackType.Unknown,
                IsPlayable: false,
                IsBrowsable: true)
        ];

        var subFolderUri = new Uri("smb://192.168.1.50/movies/SciFi/");
        var movieUri = new Uri("smb://192.168.1.50/movies/SciFi/Dune.mkv");
        service.BrowseHandler = target =>
        {
            if (target.Uri?.AbsoluteUri == subFolderUri.AbsoluteUri)
            {
                return NetworkBrowseResult.Success(
                (BrowseEntry[])[
                    new BrowseEntry(
                        "Dune.mkv",
                        null,
                        BrowseEntryKind.MediaFile,
                        NetworkProtocol.Smb,
                        movieUri,
                        null,
                        null,
                        target.SourceId,
                        MediaPlaybackType.Video,
                        IsPlayable: true,
                        IsBrowsable: false)
                ]);
            }

            return NetworkBrowseResult.Success(
            (BrowseEntry[])[
                new BrowseEntry(
                    "SciFi",
                    null,
                    BrowseEntryKind.Folder,
                    NetworkProtocol.Smb,
                    subFolderUri,
                    null,
                    null,
                    target.SourceId,
                    MediaPlaybackType.Unknown,
                    IsPlayable: false,
                    IsBrowsable: true)
            ]);
        };

        int backStateNotifications = 0;
        MediaViewModel? playedMedia = null;
        messenger.Register<BackNavigationStateChangedMessage>(this, (_, _) => backStateNotifications++);
        messenger.Register<PlayMediaMessage>(this, (_, msg) => playedMedia = msg.Value);

        await vm.LoadHubCommand.ExecuteAsync(null);
        await Assert.That(vm.SavedSources).HasSingleItem();
        await Assert.That(vm.DiscoveredServers).HasSingleItem();
        await Assert.That(vm.IsBrowsing).IsFalse();
        await Assert.That(vm.CanGoBack).IsFalse();

        await vm.BrowseSourceCommand.ExecuteAsync(saved);
        await Assert.That(vm.IsBrowsing).IsTrue();
        await Assert.That(vm.CanGoBack).IsTrue();
        await Assert.That(vm.Breadcrumbs).HasSingleItem();
        await Assert.That(vm.CurrentEntries).HasSingleItem();
        await Assert.That(backStateNotifications).IsGreaterThan(0);

        await vm.OpenEntryCommand.ExecuteAsync(vm.CurrentEntries[0]);
        await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
        await Assert.That(vm.Breadcrumbs[1]).IsEqualTo("SciFi");
        await Assert.That(vm.CurrentEntries[0].Name).IsEqualTo("Dune.mkv");

        await vm.OpenEntryCommand.ExecuteAsync(vm.CurrentEntries[0]);
        await Assert.That(playedMedia).IsNotNull();
        await Assert.That(playedMedia!.Location).IsEqualTo(movieUri.OriginalString);

        await vm.GoToBreadcrumbCommand.ExecuteAsync(0);
        await Assert.That(vm.Breadcrumbs).HasSingleItem();

        vm.GoBackCommand.Execute(null);
        await Assert.That(vm.IsBrowsing).IsFalse();
        await Assert.That(vm.CanGoBack).IsFalse();
        await Assert.That(vm.Breadcrumbs).IsEmpty();
    }

    [Test]
    public async Task BrowseSource_UnreachableHost_ShowsRetryAndRemove_AndRecoversCleanly()
    {
        (NetworkPageViewModel vm, StubNetworkSourceService service, _, _) = CreateViewModel();

        NetworkSource unreachable = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "bad_nas",
            "Offline NAS",
            NetworkProtocol.Smb,
            "192.168.1.250",
            "share",
            null,
            null,
            null,
            IsPinned: false));

        bool shouldFail = true;
        service.BrowseHandler = _ => shouldFail
            ? NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Unreachable, "Host offline")
            : NetworkBrowseResult.Success(Array.Empty<BrowseEntry>());

        await vm.BrowseSourceCommand.ExecuteAsync(unreachable);
        await Assert.That(vm.HasError).IsTrue();
        await Assert.That(vm.LastErrorKind).IsEqualTo(NetworkBrowseErrorKind.Unreachable);
        await Assert.That(vm.FailedSourceId).IsEqualTo("bad_nas");
        await Assert.That(vm.HasFailedSource).IsTrue();

        shouldFail = false;
        await vm.RetryBrowseCommand.ExecuteAsync(null);
        await Assert.That(vm.HasError).IsFalse();
        await Assert.That(vm.FailedSourceId).IsNull();

        shouldFail = true;
        await vm.RetryBrowseCommand.ExecuteAsync(null);
        await Assert.That(vm.HasError).IsTrue();

        await vm.RemoveSourceCommand.ExecuteAsync(vm.FailedSourceId);
        await Assert.That(vm.SavedSources).IsEmpty();
        await Assert.That(vm.IsBrowsing).IsFalse();
        await Assert.That(vm.HasError).IsFalse();
    }

    [Test]
    public async Task RefreshSavedSources_AndDiscoverCancellation_AreThreadSafeAndDisposeSafe()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (NetworkPageViewModel vm, StubNetworkSourceService service, _, _) =
            await dispatcher.RunAsync(CreateViewModel);

        service.BeforeListSourcesAsync = () => Task.Delay(1);
        service.AsyncDiscoverHandler = async token =>
        {
            await Task.Delay(50, token);
            return service.DiscoveredServers;
        };

        var concurrentTasks = new List<Task>(16);
        for (int i = 0; i < 8; i++)
        {
            int idx = i;
            concurrentTasks.Add(Task.Run(async () =>
            {
                await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
                    $"d_{idx}",
                    $"Server {idx}",
                    NetworkProtocol.Smb,
                    $"192.168.5.{10 + idx}",
                    "media",
                    null,
                    null,
                    null,
                    IsPinned: false));
                await vm.LoadHubCommand.ExecuteAsync(null);
            }));
        }

        await Task.WhenAll(concurrentTasks);
        await await dispatcher.RunAsync(() => vm.RefreshCommand.ExecuteAsync(null));
        await dispatcher.FlushAsync();

        await Assert.That(vm.SavedSources.Count).IsEqualTo(8);
        await Assert.That(vm.HasError).IsFalse();
    }

    [Test]
    public async Task NetworkSourcesChangedMessage_BurstWithConcurrentRefresh_UpdatesSavedSourcesOnDispatcherWithoutExceptions()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (NetworkPageViewModel vm, StubNetworkSourceService service, _, _) =
            await dispatcher.RunAsync(CreateViewModel);

        service.BeforeListSourcesAsync = () => Task.Delay(1);

        var burstTasks = new List<Task>(24);
        for (int i = 0; i < 12; i++)
        {
            int idx = i;
            burstTasks.Add(Task.Run(async () =>
            {
                await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
                    $"burst_{idx}",
                    $"NAS {idx}",
                    NetworkProtocol.Smb,
                    $"192.168.10.{10 + idx}",
                    "share",
                    null,
                    null,
                    null,
                    IsPinned: idx % 2 == 0));
                await vm.RefreshCommand.ExecuteAsync(null);
            }));
        }

        await Task.WhenAll(burstTasks);
        await await dispatcher.RunAsync(() => vm.RefreshCommand.ExecuteAsync(null));
        await dispatcher.FlushAsync();

        await Assert.That(vm.SavedSources.Count).IsEqualTo(12);
    }

    [Test]
    public async Task BrowseSource_SupersededByNewBrowseAndReturnToHub_CancelsCleanlyWithoutDisposedCtsError()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (NetworkPageViewModel vm, StubNetworkSourceService service, _, _) =
            await dispatcher.RunAsync(CreateViewModel);

        NetworkSource source1 = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "src1",
            "NAS 1",
            NetworkProtocol.Smb,
            "192.168.1.20",
            "movies",
            null,
            null,
            null,
            IsPinned: false));

        NetworkSource source2 = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "src2",
            "NAS 2",
            NetworkProtocol.Smb,
            "192.168.1.21",
            "music",
            null,
            null,
            null,
            IsPinned: false));

        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        service.AsyncBrowseHandler = async (target, _) =>
        {
            if (target.SourceId == "src1")
            {
                firstStarted.TrySetResult();
                await releaseFirst.Task;
                return NetworkBrowseResult.Success(Array.Empty<BrowseEntry>());
            }

            return NetworkBrowseResult.Success((BrowseEntry[])
            [
                new BrowseEntry(
                    "Track.flac",
                    null,
                    BrowseEntryKind.MediaFile,
                    NetworkProtocol.Smb,
                    new Uri("smb://192.168.1.21/music/Track.flac"),
                    null,
                    null,
                    target.SourceId,
                    MediaPlaybackType.Music,
                    IsPlayable: true,
                    IsBrowsable: false)
            ]);
        };

        Task firstBrowseTask = dispatcher.RunAsync(() => vm.BrowseSourceCommand.ExecuteAsync(source1)).Unwrap();
        await firstStarted.Task;

        await await dispatcher.RunAsync(() => vm.BrowseSourceCommand.ExecuteAsync(source2));
        releaseFirst.TrySetResult();
        await firstBrowseTask;
        await dispatcher.FlushAsync();

        await Assert.That(vm.HasError).IsFalse();
        await Assert.That(vm.IsBrowsing).IsTrue();
        await Assert.That(vm.CurrentEntries).HasSingleItem();
        await Assert.That(vm.CurrentEntries[0].Name).IsEqualTo("Track.flac");

        await dispatcher.RunAsync(() => vm.GoBackCommand.Execute(null));
        await dispatcher.FlushAsync();
        await Assert.That(vm.IsBrowsing).IsFalse();
        await Assert.That(vm.HasError).IsFalse();
    }

    [Test]
    public async Task GoBackCommand_InvokedOffDispatcher_StillTriggersBrowseCurrentTargetAndHubReturn()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (NetworkPageViewModel vm, StubNetworkSourceService service, _, _) =
            await dispatcher.RunAsync(CreateViewModel);

        NetworkSource source = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas_off_dispatcher",
            "Media NAS",
            NetworkProtocol.Smb,
            "192.168.1.55",
            "movies",
            null,
            null,
            null,
            IsPinned: false));

        var subFolderUri = new Uri("smb://192.168.1.55/movies/SciFi/");
        var movieUri = new Uri("smb://192.168.1.55/movies/SciFi/Arrival.mkv");
        service.BrowseHandler = target =>
        {
            if (target.Uri?.AbsoluteUri == subFolderUri.AbsoluteUri)
            {
                return NetworkBrowseResult.Success(
                (BrowseEntry[])[
                    new BrowseEntry(
                        "Arrival.mkv",
                        null,
                        BrowseEntryKind.MediaFile,
                        NetworkProtocol.Smb,
                        movieUri,
                        null,
                        null,
                        target.SourceId,
                        MediaPlaybackType.Video,
                        IsPlayable: true,
                        IsBrowsable: false)
                ]);
            }

            return NetworkBrowseResult.Success(
            (BrowseEntry[])[
                new BrowseEntry(
                    "SciFi",
                    null,
                    BrowseEntryKind.Folder,
                    NetworkProtocol.Smb,
                    subFolderUri,
                    null,
                    null,
                    target.SourceId,
                    MediaPlaybackType.Unknown,
                    IsPlayable: false,
                    IsBrowsable: true)
            ]);
        };

        await await dispatcher.RunAsync(() => vm.BrowseSourceCommand.ExecuteAsync(source));
        await await dispatcher.RunAsync(() => vm.OpenEntryCommand.ExecuteAsync(vm.CurrentEntries[0]));
        await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
        await Assert.That(vm.CurrentEntries[0].Name).IsEqualTo("Arrival.mkv");

        int browseCountBeforeGoBack = service.BrowseCalls.Count;
        var parentBrowseCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NetworkPageViewModel.IsLoading) &&
                !vm.IsLoading &&
                vm.IsBrowsing &&
                vm.Breadcrumbs.Count == 1)
            {
                parentBrowseCompleted.TrySetResult();
            }
        };

        await Task.Run(() => vm.GoBackCommand.Execute(null));
        await parentBrowseCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await dispatcher.FlushAsync();

        await Assert.That(service.BrowseCalls.Count).IsEqualTo(browseCountBeforeGoBack + 1);
        await Assert.That(vm.IsBrowsing).IsTrue();
        await Assert.That(vm.Breadcrumbs).HasSingleItem();
        await Assert.That(vm.CurrentEntries).HasSingleItem();
        await Assert.That(vm.CurrentEntries[0].Name).IsEqualTo("SciFi");
        await Assert.That(vm.HasError).IsFalse();

        await Task.Run(() => vm.GoBackCommand.Execute(null));
        await dispatcher.FlushAsync();
        await Assert.That(vm.IsBrowsing).IsFalse();
        await Assert.That(vm.CanGoBack).IsFalse();
        await Assert.That(vm.Breadcrumbs).IsEmpty();
    }
}
