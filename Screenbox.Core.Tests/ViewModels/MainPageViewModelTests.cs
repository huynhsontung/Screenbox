using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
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
using Windows.System;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class MainPageViewModelTests
{
    private static MediaViewModel CreateDummyMedia(string name = "Track 1") =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp4"))) { Name = name };

    private static (MainPageViewModel ViewModel, PlayerSettingsContext PlayerSettings, GeneralSettingsContext GeneralSettings, StubSearchService SearchService, RecordingNavigationService NavigationService) CreateViewModel(bool isXbox = false)
    {
        var storage = new MemorySettingsStorage();
        var playerSettings = new PlayerSettingsContext(storage)
        {
            RewindStep = 10,
            FastForwardStep = 15
        };
        var generalSettings = new GeneralSettingsContext(storage, new StubPlatformInfoService(isXbox));
        var searchService = new StubSearchService();
        var navigationService = new RecordingNavigationService();
        var vm = new MainPageViewModel(
            playerSettings,
            generalSettings,
            searchService,
            navigationService,
            new LibraryContext(),
            new StubLibraryCoordinator(),
            new PlaylistsContext(),
            new StubPlaylistService(),
            new StubRecentMediaCoordinator(),
            NullLogger<MainPageViewModel>.Instance);
        return (vm, playerSettings, generalSettings, searchService, navigationService);
    }

    [Test]
    public async Task HandleGamepadKey_NonGamepadKeys_PerformNoActions()
    {
        (MainPageViewModel vm, _, _, _, _) = CreateViewModel();
        int actionCount = 0;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(recipient, (_, msg) =>
        {
            msg.Reply(new QueueSession(CreateDummyMedia()));
        });
        WeakReferenceMessenger.Default.Register<ChangeTimeRequestMessage>(recipient, (_, _) => actionCount++);
        WeakReferenceMessenger.Default.Register<ChangeVolumeRequestMessage>(recipient, (_, _) => actionCount++);
        WeakReferenceMessenger.Default.Register<TogglePlayPauseMessage>(recipient, (_, _) => actionCount++);
        WeakReferenceMessenger.Default.Register<TogglePlayerVisibilityMessage>(recipient, (_, _) => actionCount++);

        try
        {
            vm.HandleGamepadKey(VirtualKey.Space);
            vm.HandleGamepadKey(VirtualKey.A);
            vm.HandleGamepadKey((VirtualKey)194);
            vm.HandleGamepadKey((VirtualKey)219);

            await Assert.That(actionCount).IsEqualTo(0);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task HandleGamepadKey_EmptyQueue_ReturnsWithoutSendingActions()
    {
        (MainPageViewModel vm, _, _, _, _) = CreateViewModel();
        int actionCount = 0;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(recipient, (_, msg) => msg.Reply(new QueueSession()));
        WeakReferenceMessenger.Default.Register<ChangeTimeRequestMessage>(recipient, (_, _) => actionCount++);
        WeakReferenceMessenger.Default.Register<ChangeVolumeRequestMessage>(recipient, (_, _) => actionCount++);
        WeakReferenceMessenger.Default.Register<TogglePlayPauseMessage>(recipient, (_, _) => actionCount++);
        WeakReferenceMessenger.Default.Register<TogglePlayerVisibilityMessage>(recipient, (_, _) => actionCount++);

        try
        {
            vm.NavigationViewDisplayMode = NavigationViewDisplayMode.Expanded;
            vm.HandleGamepadKey(VirtualKey.GamepadLeftShoulder);
            vm.HandleGamepadKey(VirtualKey.GamepadRightThumbstickUp);
            vm.HandleGamepadKey(VirtualKey.GamepadX);
            vm.HandleGamepadKey(VirtualKey.GamepadView);

            await Assert.That(actionCount).IsEqualTo(0);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task HandleGamepadKey_ShouldersAndHorizontalThumbstick_SeekAndSendOsd()
    {
        (MainPageViewModel vm, _, _, _, _) = CreateViewModel();
        List<ChangeTimeRequestMessage> seekMessages = [];
        List<PlayerOsdUpdateMessage> osdMessages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(recipient, (_, msg) => msg.Reply(new QueueSession(CreateDummyMedia())));
        WeakReferenceMessenger.Default.Register<ChangeTimeRequestMessage>(recipient, (_, msg) =>
        {
            seekMessages.Add(msg);
            TimeSpan original = TimeSpan.FromSeconds(30);
            TimeSpan updated = original + msg.Value;
            msg.Reply(new PositionChangedResult(original, updated, original, TimeSpan.FromMinutes(5)));
        });
        WeakReferenceMessenger.Default.Register<PlayerOsdUpdateMessage>(recipient, (_, msg) => osdMessages.Add(msg));

        try
        {
            vm.HandleGamepadKey(VirtualKey.GamepadLeftShoulder);
            vm.HandleGamepadKey(VirtualKey.GamepadRightThumbstickLeft);
            vm.HandleGamepadKey(VirtualKey.GamepadRightShoulder);
            vm.HandleGamepadKey(VirtualKey.GamepadRightThumbstickRight);

            await Assert.That(seekMessages.Count).IsEqualTo(4);
            await Assert.That(seekMessages[0].Value).IsEqualTo(TimeSpan.FromSeconds(-10));
            await Assert.That(seekMessages[1].Value).IsEqualTo(TimeSpan.FromSeconds(-10));
            await Assert.That(seekMessages[2].Value).IsEqualTo(TimeSpan.FromSeconds(15));
            await Assert.That(seekMessages[3].Value).IsEqualTo(TimeSpan.FromSeconds(15));
            await Assert.That(seekMessages[0].IsOffset).IsTrue();
            await Assert.That(seekMessages[0].Debounce).IsFalse();

            await Assert.That(osdMessages.Count).IsEqualTo(4);
            await Assert.That(osdMessages[0].Kind).IsEqualTo(PlaybackCommandKind.Rewind);
            await Assert.That(osdMessages[2].Kind).IsEqualTo(PlaybackCommandKind.FastForward);
            await Assert.That(osdMessages[0].HasBadge).IsTrue();
            await Assert.That(osdMessages[0].HasMessage).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task HandleGamepadKey_Triggers_SeekFourXOnlyWhenPlayerVisible()
    {
        (MainPageViewModel vm, _, _, _, _) = CreateViewModel();
        List<ChangeTimeRequestMessage> seekMessages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(recipient, (_, msg) => msg.Reply(new QueueSession(CreateDummyMedia())));
        WeakReferenceMessenger.Default.Register<ChangeTimeRequestMessage>(recipient, (_, msg) =>
        {
            seekMessages.Add(msg);
            msg.Reply(new PositionChangedResult(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1) + msg.Value, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10)));
        });

        try
        {
            vm.PlayerVisible = false;
            vm.HandleGamepadKey(VirtualKey.GamepadLeftTrigger);
            vm.HandleGamepadKey(VirtualKey.GamepadRightTrigger);
            await Assert.That(seekMessages).IsEmpty();

            vm.PlayerVisible = true;
            vm.HandleGamepadKey(VirtualKey.GamepadLeftTrigger);
            vm.HandleGamepadKey(VirtualKey.GamepadRightTrigger);

            await Assert.That(seekMessages.Count).IsEqualTo(2);
            await Assert.That(seekMessages[0].Value).IsEqualTo(TimeSpan.FromSeconds(-40));
            await Assert.That(seekMessages[1].Value).IsEqualTo(TimeSpan.FromSeconds(60));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task HandleGamepadKey_VerticalThumbstickAndGamepadX_AdjustVolumeAndTogglePlayback()
    {
        (MainPageViewModel vm, _, _, _, _) = CreateViewModel();
        List<ChangeVolumeRequestMessage> volumeMessages = [];
        List<PlayerOsdUpdateMessage> osdMessages = [];
        List<TogglePlayPauseMessage> playPauseMessages = [];
        int currentVolume = 50;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(recipient, (_, msg) => msg.Reply(new QueueSession(CreateDummyMedia())));
        WeakReferenceMessenger.Default.Register<ChangeVolumeRequestMessage>(recipient, (_, msg) =>
        {
            volumeMessages.Add(msg);
            currentVolume += msg.Value;
            msg.Reply(currentVolume);
        });
        WeakReferenceMessenger.Default.Register<PlayerOsdUpdateMessage>(recipient, (_, msg) => osdMessages.Add(msg));
        WeakReferenceMessenger.Default.Register<TogglePlayPauseMessage>(recipient, (_, msg) => playPauseMessages.Add(msg));

        try
        {
            vm.HandleGamepadKey(VirtualKey.GamepadRightThumbstickUp);
            vm.HandleGamepadKey(VirtualKey.GamepadRightThumbstickDown);
            vm.HandleGamepadKey(VirtualKey.GamepadX);

            await Assert.That(volumeMessages.Count).IsEqualTo(2);
            await Assert.That(volumeMessages[0].Value).IsEqualTo(2);
            await Assert.That(volumeMessages[0].IsOffset).IsTrue();
            await Assert.That(volumeMessages[1].Value).IsEqualTo(-2);

            await Assert.That(osdMessages.Count).IsEqualTo(2);
            await Assert.That(osdMessages[0].Kind).IsEqualTo(PlaybackCommandKind.Volume);
            await Assert.That(osdMessages[0].Value).IsEqualTo(52);
            await Assert.That(osdMessages[0].HasBadge).IsTrue();
            await Assert.That(osdMessages[0].HasMessage).IsTrue();
            await Assert.That(osdMessages[1].Value).IsEqualTo(50);

            await Assert.That(playPauseMessages).HasSingleItem();
            await Assert.That(playPauseMessages[0].ShowBadge).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task HandleGamepadKey_GamepadView_TogglesAcrossAllNavigationViewDisplayModes()
    {
        (MainPageViewModel vm, _, _, _, _) = CreateViewModel();
        int toggleVisibilityCount = 0;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(recipient, (_, msg) => msg.Reply(new QueueSession(CreateDummyMedia())));
        WeakReferenceMessenger.Default.Register<TogglePlayerVisibilityMessage>(recipient, (_, _) => toggleVisibilityCount++);

        try
        {
            vm.NavigationViewDisplayMode = NavigationViewDisplayMode.Expanded;
            vm.PlayerVisible = false;
            vm.HandleGamepadKey(VirtualKey.GamepadView);
            await Assert.That(toggleVisibilityCount).IsEqualTo(1);

            vm.NavigationViewDisplayMode = NavigationViewDisplayMode.Compact;
            vm.PlayerVisible = false;
            vm.HandleGamepadKey(VirtualKey.GamepadView);
            await Assert.That(toggleVisibilityCount).IsEqualTo(2);

            vm.NavigationViewDisplayMode = NavigationViewDisplayMode.Minimal;
            vm.PlayerVisible = false;
            vm.HandleGamepadKey(VirtualKey.GamepadView);
            await Assert.That(toggleVisibilityCount).IsEqualTo(3);

            vm.NavigationViewDisplayMode = NavigationViewDisplayMode.Compact;
            vm.PlayerVisible = true;
            vm.HandleGamepadKey(VirtualKey.GamepadView);
            await Assert.That(toggleVisibilityCount).IsEqualTo(4);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task TenFootModeChangedMessage_UpdatesIsTenFootEnabled_PreservingSearchAndGamepadView()
    {
        (MainPageViewModel vm, _, GeneralSettingsContext generalSettings, _, _) = CreateViewModel(isXbox: false);
        int toggleVisibilityCount = 0;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(recipient, (_, msg) => msg.Reply(new QueueSession(CreateDummyMedia())));
        WeakReferenceMessenger.Default.Register<TogglePlayerVisibilityMessage>(recipient, (_, _) => toggleVisibilityCount++);

        try
        {
            await Assert.That(vm.IsTenFootEnabled).IsFalse();
            vm.SearchQuery = "concert";

            generalSettings.UseTenFootUi = true;
            await Assert.That(vm.IsTenFootEnabled).IsTrue();
            await Assert.That(vm.SearchQuery).IsEqualTo("concert");

            vm.NavigationViewDisplayMode = NavigationViewDisplayMode.Minimal;
            vm.PlayerVisible = false;
            vm.HandleGamepadKey(VirtualKey.GamepadView);
            await Assert.That(toggleVisibilityCount).IsEqualTo(1);

            generalSettings.UseTenFootUi = false;
            await Assert.That(vm.IsTenFootEnabled).IsFalse();
            await Assert.That(vm.SearchQuery).IsEqualTo("concert");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task SubmitSearch_TrimsQueryAndSkipsWhitespaceOnly()
    {
        (MainPageViewModel vm, _, _, StubSearchService searchService, RecordingNavigationService navigationService) = CreateViewModel();
        var expectedResult = new SearchResult(
            "rock",
            ImmutableList<MediaViewModel>.Empty,
            ImmutableList<MediaViewModel>.Empty,
            ImmutableList<ArtistViewModel>.Empty,
            ImmutableList<AlbumViewModel>.Empty,
            ImmutableList<PlaylistViewModel>.Empty);
        searchService.SearchResultToReturn = expectedResult;

        try
        {
            vm.SubmitSearch("   ");
            await Assert.That(searchService.SearchQueries).IsEmpty();
            await Assert.That(navigationService.NavigateCalls).IsEmpty();

            vm.SubmitSearch("  rock  ");
            await Assert.That(searchService.SearchQueries).HasSingleItem();
            await Assert.That(searchService.SearchQueries[0]).IsEqualTo("rock");
            await Assert.That(navigationService.NavigateCalls).HasSingleItem();
            await Assert.That(navigationService.NavigateCalls[0].ViewModelType).IsEqualTo(typeof(SearchResultPageViewModel));
            await Assert.That(navigationService.NavigateCalls[0].Parameter).IsSameReferenceAs(expectedResult);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task UpdateSearchSuggestions_AndClearSearchSuggestions_MaintainsCollectionCleanly()
    {
        (MainPageViewModel vm, _, _, StubSearchService searchService, _) = CreateViewModel();
        var first = new SearchSuggestion(SearchSuggestionType.Song, "Alpha");
        var second = new SearchSuggestion(SearchSuggestionType.Artist, "Beta");
        var third = new SearchSuggestion(SearchSuggestionType.Album, "Gamma");

        try
        {
            searchService.SuggestionsToReturn = (SearchSuggestion[])[first, second, third];
            vm.UpdateSearchSuggestions("a");
            await Assert.That(vm.SearchSuggestions.Count).IsEqualTo(3);

            var secondUpdated = new SearchSuggestion(SearchSuggestionType.Video, "Beta Video");
            searchService.SuggestionsToReturn = (SearchSuggestion[])[first, secondUpdated];
            vm.UpdateSearchSuggestions("al");
            await Assert.That(vm.SearchSuggestions.Count).IsEqualTo(2);
            await Assert.That(vm.SearchSuggestions[0]).IsSameReferenceAs(first);
            await Assert.That(vm.SearchSuggestions[1]).IsSameReferenceAs(secondUpdated);

            vm.ClearSearchSuggestions();
            await Assert.That(vm.SearchSuggestions).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task SelectSuggestion_RoutesByDataType()
    {
        (MainPageViewModel vm, _, _, _, RecordingNavigationService navigationService) = CreateViewModel();
        var isolatedMessenger = new StrongReferenceMessenger();
        var media = CreateDummyMedia("Song 1");
        var album = new AlbumViewModel("Album 1", "Artist 1", isolatedMessenger);
        var artist = new ArtistViewModel("Artist 1", isolatedMessenger);
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(new RecordingFilesService()), new LibraryContext());
        var playlist = new PlaylistViewModel(new StubPlaylistService(), null!, mediaFactory, NullLogger<PlaylistViewModel>.Instance, isolatedMessenger);

        List<MediaViewModel> playedMedia = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<PlayMediaMessage>(recipient, (_, msg) => playedMedia.Add(msg.Value));

        try
        {
            vm.SelectSuggestion(new SearchSuggestion(SearchSuggestionType.None, "No match", null));
            await Assert.That(playedMedia).IsEmpty();
            await Assert.That(navigationService.NavigateCalls).IsEmpty();

            vm.SelectSuggestion(new SearchSuggestion(SearchSuggestionType.Song, media.Name, media));
            await Assert.That(playedMedia).HasSingleItem();
            await Assert.That(playedMedia[0]).IsSameReferenceAs(media);

            vm.SelectSuggestion(new SearchSuggestion(SearchSuggestionType.Album, album.Name, album));
            vm.SelectSuggestion(new SearchSuggestion(SearchSuggestionType.Artist, artist.Name, artist));
            vm.SelectSuggestion(new SearchSuggestion(SearchSuggestionType.Playlist, playlist.Name, playlist));

            await Assert.That(navigationService.NavigateCalls.Count).IsEqualTo(3);
            await Assert.That(navigationService.NavigateCalls[0]).IsEqualTo((typeof(AlbumDetailsPageViewModel), (object?)album));
            await Assert.That(navigationService.NavigateCalls[1]).IsEqualTo((typeof(ArtistDetailsPageViewModel), (object?)artist));
            await Assert.That(navigationService.NavigateCalls[2]).IsEqualTo((typeof(PlaylistDetailsPageViewModel), (object?)playlist));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task TryGetPageTypeFromParameter_ResolvesNavigationMetadataAndRejectsInvalidInput()
    {
        (MainPageViewModel vm, _, _, _, RecordingNavigationService navigationService) = CreateViewModel();
        navigationService.PageMappings[typeof(MusicPageViewModel)] = typeof(MusicPageViewModel);

        var commonNav = new RecordingNavigationService();
        CommonViewModel? commonVm = null;

        try
        {
            var filesService = new RecordingFilesService();
            var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), new StubPlatformInfoService());
            var pickerService = new InAppPickerService(filesService, new StubPlatformInfoService(), generalSettings);
            var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
            commonVm = new CommonViewModel(
                commonNav,
                pickerService,
                mediaFactory,
                new PlayerSettingsContext(new MemorySettingsStorage()),
                generalSettings,
                new StubQueueService(),
                new PlaylistsContext());

            commonVm.OpenAlbumCommand.Execute(new AlbumViewModel("Album 1", "Artist 1", new StrongReferenceMessenger()));
            object? capturedMetadata = commonNav.NavigateCalls[0].Parameter;

            bool resolved = vm.TryGetPageTypeFromParameter(capturedMetadata, out Type pageType);
            await Assert.That(resolved).IsTrue();
            await Assert.That(pageType).IsEqualTo(typeof(MusicPageViewModel));

            bool nullResolved = vm.TryGetPageTypeFromParameter(null, out Type nullPageType);
            await Assert.That(nullResolved).IsFalse();
            await Assert.That(nullPageType).IsEqualTo(typeof(object));

            bool plainResolved = vm.TryGetPageTypeFromParameter("plain-string", out Type plainPageType);
            await Assert.That(plainResolved).IsFalse();
            await Assert.That(plainPageType).IsEqualTo(typeof(object));
        }
        finally
        {
            if (commonVm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(commonVm);
            }

            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task MessengerReceivers_UpdatePlayerVisibilityDisplayModeAndCriticalError()
    {
        (MainPageViewModel vm, _, _, _, _) = CreateViewModel();

        try
        {
            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<PlayerVisibilityState>(
                this,
                "Visibility",
                PlayerVisibilityState.Hidden,
                PlayerVisibilityState.Visible));
            await Assert.That(vm.PlayerVisible).IsTrue();
            await Assert.That(vm.ShouldUseMargin).IsTrue();

            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<PlayerVisibilityState>(
                this,
                "Visibility",
                PlayerVisibilityState.Visible,
                PlayerVisibilityState.Hidden));
            await Assert.That(vm.PlayerVisible).IsFalse();
            await Assert.That(vm.ShouldUseMargin).IsFalse();

            vm.NavigationViewDisplayMode = NavigationViewDisplayMode.Minimal;
            NavigationViewDisplayMode repliedMode = WeakReferenceMessenger.Default.Send(new NavigationViewDisplayModeRequestMessage());
            await Assert.That(repliedMode).IsEqualTo(NavigationViewDisplayMode.Minimal);

            WeakReferenceMessenger.Default.Send(new CriticalErrorMessage("Codec failure"));
            await Assert.That(vm.HasCriticalError).IsTrue();
            await Assert.That(vm.CriticalErrorMessage).IsEqualTo("Codec failure");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
