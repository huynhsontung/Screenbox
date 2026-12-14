using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class CommonViewModelTests
{
    private static (CommonViewModel ViewModel, RecordingFilesService FilesService, RecordingNavigationService NavigationService, StubQueueService QueueService, PlayerSettingsContext PlayerSettings, object DisplayModeRecipient) CreateViewModel(bool isXbox = false)
    {
        object displayModeRecipient = new();
        WeakReferenceMessenger.Default.Register<NavigationViewDisplayModeRequestMessage>(
            displayModeRecipient,
            (_, msg) => msg.Reply(NavigationViewDisplayMode.Expanded));

        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var navigationService = new RecordingNavigationService();
        var queueService = new StubQueueService();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var vm = new CommonViewModel(
            navigationService,
            pickerService,
            mediaFactory,
            playerSettings,
            generalSettings,
            queueService,
            new PlaylistsContext());

        return (vm, filesService, navigationService, queueService, playerSettings, displayModeRecipient);
    }

    [Test]
    public async Task OpenFilesCommand_WhenPickerCancelledOrEmpty_DoesNothing()
    {
        (CommonViewModel vm, RecordingFilesService filesService, _, StubQueueService queueService, _, object recipient) = CreateViewModel();
        int setQueueCount = 0;
        int notificationCount = 0;
        WeakReferenceMessenger.Default.Register<SetQueueMessage>(recipient, (_, _) => setQueueCount++);
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, _) => notificationCount++);

        try
        {
            filesService.PickMultipleFilesResult = null;
            await vm.OpenFilesCommand.ExecuteAsync(null);

            filesService.PickMultipleFilesResult = Array.Empty<StorageFile>();
            await vm.OpenFilesCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickMultipleFilesCalls.Count).IsEqualTo(2);
            await Assert.That(queueService.TryCreateQueueCalls).IsEmpty();
            await Assert.That(setQueueCount).IsEqualTo(0);
            await Assert.That(notificationCount).IsEqualTo(0);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    [NotInParallel(["DefaultMessenger", "PlayFiles"])]
    public async Task OpenFilesCommand_WhenFilesPicked_CreatesQueueAndSendsSetQueueMessage()
    {
        using var fixture = new TestDirectoryFixture();
        string filePath = Path.Combine(fixture.DirectoryPath, "video.mp4");
        await File.WriteAllBytesAsync(filePath, [0x01, 0x02]);
        StorageFile file = await StorageFile.GetFileFromPathAsync(filePath);

        (CommonViewModel vm, RecordingFilesService filesService, _, StubQueueService queueService, _, object recipient) = CreateViewModel();
        var media = new MediaViewModel(new FileMediaSource(file));
        var expectedQueue = new QueueSession(media);
        filesService.PickMultipleFilesResult = (StorageFile[])[file];
        queueService.CreateQueueResult = expectedQueue;

        List<SetQueueMessage> sentQueues = [];
        WeakReferenceMessenger.Default.Register<SetQueueMessage>(recipient, (_, msg) => sentQueues.Add(msg));

        try
        {
            await vm.OpenFilesCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickMultipleFilesCalls).HasSingleItem();
            await Assert.That(queueService.TryCreateQueueCalls).HasSingleItem();
            await Assert.That(sentQueues).HasSingleItem();
            await Assert.That(sentQueues[0].Value).IsSameReferenceAs(expectedQueue);
            await Assert.That(sentQueues[0].ShouldPlay).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task OpenFilesCommand_WhenPickerThrowsUnauthorizedOrIoException_SendsErrorNotification()
    {
        (CommonViewModel vm, RecordingFilesService filesService, _, _, _, object recipient) = CreateViewModel();
        List<NotificationMessage> notifications = [];
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            filesService.ExceptionToThrowOnPick = new UnauthorizedAccessException("Access denied");
            await vm.OpenFilesCommand.ExecuteAsync(null);

            filesService.ExceptionToThrowOnPick = new IOException("Disk read failure");
            await vm.OpenFilesCommand.ExecuteAsync(null);

            await Assert.That(notifications.Count).IsEqualTo(2);
            await Assert.That(notifications[0].Level).IsEqualTo(NotificationLevel.Error);
            await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.FileOpenFailed);
            await Assert.That(notifications[0].Message).IsEqualTo("Access denied");
            await Assert.That(notifications[1].Level).IsEqualTo(NotificationLevel.Error);
            await Assert.That(notifications[1].Kind).IsEqualTo(NotificationKind.FileOpenFailed);
            await Assert.That(notifications[1].Message).IsEqualTo("Disk read failure");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task NavigationAndStateHelpers_WorkCorrectly()
    {
        (CommonViewModel vm, _, RecordingNavigationService navigationService, _, PlayerSettingsContext playerSettings, object recipient) = CreateViewModel();

        try
        {
            vm.OpenAlbumCommand.Execute(null);
            vm.OpenArtistCommand.Execute(null);
            vm.OpenPlaylistCommand.Execute(null);
            await Assert.That(navigationService.NavigateCalls).IsEmpty();

            var album = new AlbumViewModel("Album 1", "Artist 1", new StrongReferenceMessenger());
            vm.OpenAlbumCommand.Execute(album);
            await Assert.That(navigationService.NavigateCalls).HasSingleItem();
            await Assert.That(navigationService.NavigateCalls[0].ViewModelType).IsEqualTo(typeof(AlbumDetailsPageViewModel));

            vm.SavePageState("state-1", "HomePage", 1);
            await Assert.That(vm.TryGetPageState("HomePage", 1, out object? saved)).IsTrue();
            await Assert.That(saved).IsEqualTo("state-1");
            await Assert.That(vm.TryGetPageState("HomePage", 2, out _)).IsFalse();

            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<PlayerVisibilityState>(
                this,
                "Visibility",
                PlayerVisibilityState.Visible,
                PlayerVisibilityState.Hidden));
            await Assert.That(vm.ScrollBarMargin).IsEqualTo(new Thickness(0));
            await Assert.That(vm.FooterBottomPaddingMargin).IsEqualTo(new Thickness(0));
            await Assert.That(vm.FooterBottomPaddingHeight).IsEqualTo(0);

            playerSettings.AdvancedMode = true;
            await Assert.That(vm.IsAdvancedModeEnabled).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task TenFootLayoutTokens_ReactToTenFootAndDisplayModeChanges()
    {
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NavigationViewDisplayModeRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(NavigationViewDisplayMode.Expanded));

        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox: false);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var vm = new CommonViewModel(
            new RecordingNavigationService(),
            new InAppPickerService(filesService, platformInfo, generalSettings),
            new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext()),
            new PlayerSettingsContext(new MemorySettingsStorage()),
            generalSettings,
            new StubQueueService(),
            new PlaylistsContext());

        try
        {
            await Assert.That(vm.IsTenFootEnabled).IsFalse();
            await Assert.That(vm.EffectiveContentPagePadding).IsEqualTo(TenFootLayoutMetrics.DesktopPagePadding);
            await Assert.That(vm.EffectiveGridViewPagePadding).IsEqualTo(TenFootLayoutMetrics.DesktopGridViewPagePadding);

            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<NavigationViewDisplayMode>(
                this,
                nameof(CommonViewModel.NavigationViewDisplayMode),
                NavigationViewDisplayMode.Expanded,
                NavigationViewDisplayMode.Minimal));

            await Assert.That(vm.EffectiveContentPagePadding).IsEqualTo(TenFootLayoutMetrics.DesktopPageMinimalPadding);
            await Assert.That(vm.EffectiveGridViewPagePadding).IsEqualTo(TenFootLayoutMetrics.DesktopGridViewPageMinimalPadding);

            generalSettings.UseTenFootUi = true;
            await Assert.That(vm.IsTenFootEnabled).IsTrue();
            await Assert.That(vm.EffectiveContentPagePadding).IsEqualTo(TenFootLayoutMetrics.TvSafePageMinimalPadding);
            await Assert.That(vm.EffectiveGridViewPagePadding).IsEqualTo(TenFootLayoutMetrics.TvSafeGridViewPageMinimalPadding);
            await Assert.That(vm.EffectiveContentPagePadding.Left >= 32 && vm.EffectiveContentPagePadding.Top >= 24 && vm.EffectiveContentPagePadding.Right >= 32 && vm.EffectiveContentPagePadding.Bottom >= 24).IsTrue();
            await Assert.That(vm.EffectiveGridViewPagePadding.Left >= 32 && vm.EffectiveGridViewPagePadding.Top >= 24 && vm.EffectiveGridViewPagePadding.Right >= 32 && vm.EffectiveGridViewPagePadding.Bottom >= 24).IsTrue();

            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<NavigationViewDisplayMode>(
                this,
                nameof(CommonViewModel.NavigationViewDisplayMode),
                NavigationViewDisplayMode.Minimal,
                NavigationViewDisplayMode.Compact));

            await Assert.That(vm.EffectiveContentPagePadding).IsEqualTo(TenFootLayoutMetrics.TvSafePagePadding);
            await Assert.That(vm.EffectiveGridViewPagePadding).IsEqualTo(TenFootLayoutMetrics.TvSafeGridViewPagePadding);
            await Assert.That(vm.EffectiveGridViewPagePadding.Left >= 32 && vm.EffectiveGridViewPagePadding.Top >= 24 && vm.EffectiveGridViewPagePadding.Right >= 32 && vm.EffectiveGridViewPagePadding.Bottom >= 24).IsTrue();

            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<NavigationViewDisplayMode>(
                this,
                nameof(CommonViewModel.NavigationViewDisplayMode),
                NavigationViewDisplayMode.Compact,
                NavigationViewDisplayMode.Expanded));

            await Assert.That(vm.EffectiveContentPagePadding).IsEqualTo(TenFootLayoutMetrics.TvSafePagePadding);
            await Assert.That(vm.EffectiveGridViewPagePadding).IsEqualTo(TenFootLayoutMetrics.TvSafeGridViewPagePadding);
            await Assert.That(vm.EffectiveGridViewPagePadding.Left >= 32 && vm.EffectiveGridViewPagePadding.Top >= 24 && vm.EffectiveGridViewPagePadding.Right >= 32 && vm.EffectiveGridViewPagePadding.Bottom >= 24).IsTrue();

            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<PlayerVisibilityState>(
                this,
                "Visibility",
                PlayerVisibilityState.Hidden,
                PlayerVisibilityState.Minimal));

            await Assert.That(vm.ScrollBarMargin).IsEqualTo(TenFootLayoutMetrics.TvSafeScrollBarMargin);
            await Assert.That(vm.FooterBottomPaddingMargin).IsEqualTo(TenFootLayoutMetrics.TvSafeBottomMargin);
            await Assert.That(vm.FooterBottomPaddingHeight).IsEqualTo(TenFootLayoutMetrics.TvSafeBottomPaddingHeight);

            generalSettings.UseTenFootUi = false;
            await Assert.That(vm.IsTenFootEnabled).IsFalse();
            await Assert.That(vm.EffectiveContentPagePadding).IsEqualTo(TenFootLayoutMetrics.DesktopPagePadding);
            await Assert.That(vm.ScrollBarMargin).IsEqualTo(TenFootLayoutMetrics.DesktopScrollBarMargin);
            await Assert.That(vm.FooterBottomPaddingMargin).IsEqualTo(TenFootLayoutMetrics.DesktopBottomMargin);
            await Assert.That(vm.FooterBottomPaddingHeight).IsEqualTo(TenFootLayoutMetrics.DesktopBottomPaddingHeight);

            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<PlayerVisibilityState>(
                this,
                "Visibility",
                PlayerVisibilityState.Minimal,
                PlayerVisibilityState.Visible));

            await Assert.That(vm.ScrollBarMargin).IsEqualTo(TenFootLayoutMetrics.DesktopScrollBarMargin);
            await Assert.That(vm.FooterBottomPaddingMargin).IsEqualTo(TenFootLayoutMetrics.DesktopBottomMargin);
            await Assert.That(vm.FooterBottomPaddingHeight).IsEqualTo(TenFootLayoutMetrics.DesktopBottomPaddingHeight);
            await Assert.That(vm.ScrollBarMargin.Bottom).IsEqualTo(142);
            await Assert.That(vm.FooterBottomPaddingMargin.Bottom).IsEqualTo(148);
            await Assert.That(vm.FooterBottomPaddingHeight).IsEqualTo(148);

            await Assert.That(TenFootLayoutMetrics.TvSafePagePadding.Left).IsGreaterThanOrEqualTo(48);
            await Assert.That(TenFootLayoutMetrics.TvSafePagePadding.Right).IsGreaterThanOrEqualTo(48);
            await Assert.That(TenFootLayoutMetrics.TvSafePagePadding.Top).IsGreaterThanOrEqualTo(24);
            await Assert.That(TenFootLayoutMetrics.TvSafePagePadding.Bottom).IsGreaterThanOrEqualTo(24);
            await Assert.That(TenFootLayoutMetrics.GetMainContentGridPadding(true)).IsEqualTo(TenFootLayoutMetrics.TvSafeMainContentGridPadding);
            await Assert.That(TenFootLayoutMetrics.GetMainContentGridPadding(false)).IsEqualTo(TenFootLayoutMetrics.DesktopMainContentGridPadding);
            await Assert.That(TenFootLayoutMetrics.GetHeaderNavViewMargin(true, false).Left).IsEqualTo(48);
            await Assert.That(TenFootLayoutMetrics.GetHeaderNavViewMargin(true, true).Left).IsEqualTo(32);
            await Assert.That(TenFootLayoutMetrics.DesktopScrollBarMargin.Bottom).IsEqualTo(142);
            await Assert.That(TenFootLayoutMetrics.DesktopBottomMargin.Bottom).IsEqualTo(148);
            await Assert.That(TenFootLayoutMetrics.TvSafeScrollBarMargin.Bottom).IsEqualTo(142);
            await Assert.That(TenFootLayoutMetrics.TvSafeBottomMargin.Bottom).IsEqualTo(148);

            generalSettings.UseTenFootUi = true;
            await Assert.That(vm.ScrollBarMargin.Bottom).IsEqualTo(142);
            await Assert.That(vm.FooterBottomPaddingMargin.Bottom).IsEqualTo(148);
            await Assert.That(vm.FooterBottomPaddingHeight).IsEqualTo(148);
            await Assert.That(vm.FooterBottomPaddingHeight).IsGreaterThanOrEqualTo(138);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task OpenFilesCommand_OnXbox_UsesInAppPickerWithZeroSystemPickerCallsAndPlaysNetworkEntry()
    {
        (CommonViewModel vm, RecordingFilesService filesService, _, _, _, object recipient) = CreateViewModel(isXbox: true);
        var networkEntry = new BrowseEntry(
            "Movie.mkv",
            ".mkv",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            new Uri("smb://nas/movies/Movie.mkv"),
            null,
            null,
            "src1",
            MediaPlaybackType.Video,
            IsPlayable: true,
            IsBrowsable: false);

        List<SetQueueMessage> sentQueues = [];
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[], (BrowseEntry[])[networkEntry])));
        WeakReferenceMessenger.Default.Register<SetQueueMessage>(
            recipient,
            (_, msg) => sentQueues.Add(msg));

        try
        {
            await vm.OpenFilesCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();
            await Assert.That(sentQueues).HasSingleItem();
            await Assert.That(sentQueues[0].ShouldPlay).IsTrue();
            await Assert.That(sentQueues[0].Value.Items).HasSingleItem();
            await Assert.That(sentQueues[0].Value.Items[0].Media.Name).IsEqualTo("Movie.mkv");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }
}
