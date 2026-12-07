using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Devices.Enumeration;
using Windows.Globalization;
using Windows.Storage;
using Windows.Storage.AccessCache;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class SettingsPageViewModel : ObservableRecipient,
    IRecipient<SettingsChangedMessage>,
    IRecipient<DiscordStatusChangedMessage>
{
    [ObservableProperty] public partial int PlayerAutoResize { get; set; }
    [ObservableProperty] public partial int PlayerRewindStep { get; set; }
    [ObservableProperty] public partial int PlayerFastForwardStep { get; set; }
    [ObservableProperty] public partial PlaybackActionKind PlayerGestureTap { get; set; }
    [ObservableProperty] public partial PlaybackActionKind PlayerGestureSwipeUp { get; set; }
    [ObservableProperty] public partial PlaybackActionKind PlayerGestureSwipeDown { get; set; }
    [ObservableProperty] public partial PlaybackActionKind PlayerGestureSwipeLeft { get; set; }
    [ObservableProperty] public partial PlaybackActionKind PlayerGestureSwipeRight { get; set; }
    [ObservableProperty] public partial bool PlayerGestureSlideVertical { get; set; }
    [ObservableProperty] public partial bool PlayerGestureSlideHorizontal { get; set; }
    [ObservableProperty] public partial bool PlayerGesturePressAndHold { get; set; }
    [ObservableProperty] public partial bool PlayerShowControls { get; set; }
    [ObservableProperty] public partial bool PlayerShowChapters { get; set; }
    [ObservableProperty] public partial int PlayerControlsHideDelay { get; set; }
    [ObservableProperty] public partial int VolumeBoost { get; set; }

    /// <summary>
    /// Gets or sets the subtitle size as a percentage. It is a double because it binds to a slider.
    /// </summary>
    [ObservableProperty] public partial double SubtitleScale { get; set; }

    [ObservableProperty] public partial bool UseIndexer { get; set; }
    [ObservableProperty] public partial bool ShowRecent { get; set; }
    [ObservableProperty] public partial int Theme { get; set; }

    /// <summary>Gets or sets the accent mode, as the index of an <see cref="AccentOption"/>.</summary>
    [ObservableProperty] public partial int AccentMode { get; set; }

    /// <summary>Gets or sets the custom accent colour, as <c>#RRGGBB</c>, or empty before one is picked.</summary>
    [ObservableProperty] public partial string CustomAccent { get; set; }

    /// <summary>Gets or sets the tile size, as the index of a <see cref="TileSizeOption"/>.</summary>
    [ObservableProperty] public partial int TileSize { get; set; }

    [ObservableProperty] public partial bool BackgroundGlow { get; set; }
    [ObservableProperty] public partial bool EnqueueAllFilesInFolder { get; set; }
    [ObservableProperty] public partial bool RestorePlaybackPosition { get; set; }
    [ObservableProperty] public partial bool SearchRemovableStorage { get; set; }
    [ObservableProperty] public partial bool AdvancedMode { get; set; }
    [ObservableProperty] public partial int VideoUpscaling { get; set; }
    [ObservableProperty] public partial bool UseMultipleInstances { get; set; }
    [ObservableProperty] public partial string GlobalArguments { get; set; }
    [ObservableProperty] public partial bool IsRelaunchRequired { get; set; }
    [ObservableProperty] public partial int SelectedLanguage { get; set; }
    [ObservableProperty] public partial bool PersistPlaybackPosition { get; set; }
    [ObservableProperty] public partial StorageFolder? FrameCaptureFolder { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanLibraryMetadataCommand))]
    public partial bool MetadataEnabled { get; set; }

    [ObservableProperty] public partial bool MetadataUseAniList { get; set; }
    [ObservableProperty] public partial bool MetadataUseJikan { get; set; }
    [ObservableProperty] public partial bool MetadataUseTmdb { get; set; }

    // Verified against this project's SDK target: unlike classic UWP, PasswordBox.Password here is
    // a real DependencyProperty (PasswordProperty), so it binds directly via {x:Bind, Mode=TwoWay}
    // like every other control on this page - no PasswordChanged code-behind handler needed.
    [ObservableProperty] public partial string TmdbApiKey { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanLibraryMetadataCommand))]
    public partial bool IsScanningLibraryMetadata { get; set; }

    [ObservableProperty] public partial int MetadataScanProgress { get; set; }

    /// <summary>Gets or sets whether Discord shows what is playing.</summary>
    [ObservableProperty] public partial bool DiscordEnabled { get; set; }

    /// <summary>Gets or sets whether Discord shows a poster from the web.</summary>
    [ObservableProperty] public partial bool DiscordShowArtwork { get; set; }

    /// <summary>Gets or sets whether Discord shows the episode's own title.</summary>
    [ObservableProperty] public partial bool DiscordShowEpisodeTitle { get; set; }

    /// <summary>Gets where the Discord activity stands.</summary>
    [ObservableProperty] public partial DiscordStatus DiscordConnectionStatus { get; set; }

    public ObservableCollection<StorageFolder> MusicLocations { get; }

    public ObservableCollection<StorageFolder> VideoLocations { get; }

    public ObservableCollection<StorageFolder> RemovableStorageFolders { get; }

    public List<LanguageInfo> AvailableLanguages { get; }

    public IReadOnlyList<int> PlayerSeekStepOptions { get; } = new[] { 5, 10, 15, 20, 30 };

    public IReadOnlyList<int> PlayerControlsHideDelayOptions { get; } = new[] { 1, 2, 3, 4, 5 };

    public IReadOnlyList<PlaybackActionKind> GestureOptions { get; } = Enum.GetValues<PlaybackActionKind>();

    private readonly ISettingsService _settingsService;
    private readonly IFilesService _filesService;
    private readonly LibraryContext _libraryContext;
    private readonly RecentContext _recentContext;
    private readonly ILibraryCoordinator _libraryCoordinator;
    private readonly IMetadataScrapeCoordinator _metadataScrapeCoordinator;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _storageDeviceRefreshTimer;
    private readonly DeviceWatcher? _portableStorageDeviceWatcher;
    private readonly IPlaybackProgressTracker _playbackProgressTracker;
    private readonly IDiscordPresenceService _discordPresenceService;
    private readonly ILogger<SettingsPageViewModel> _logger;
    private static InitialValues? _initialValues;
    private StorageLibrary? _videosLibrary;
    private StorageLibrary? _musicLibrary;
    private CancellationTokenSource? _metadataScanCts;

    private record InitialValues(string GlobalArguments, bool AdvancedMode, int VideoUpscaling, int Language, int AccentMode, string CustomAccent, ThemeOption Theme)
    {
        public ThemeOption Theme { get; } = Theme;
        public string GlobalArguments { get; } = GlobalArguments;
        public bool AdvancedMode { get; } = AdvancedMode;
        public int VideoUpscaling { get; } = VideoUpscaling;
        public int Language { get; } = Language;
        public int AccentMode { get; } = AccentMode;
        public string CustomAccent { get; } = CustomAccent;
    }

    public SettingsPageViewModel(
        ISettingsService settingsService,
        IFilesService filesService,
        LibraryContext libraryContext,
        RecentContext recentContext,
        ILibraryCoordinator libraryCoordinator,
        IMetadataScrapeCoordinator metadataScrapeCoordinator,
        IPlaybackProgressTracker playbackProgressTracker,
        IDiscordPresenceService discordPresenceService,
        ILogger<SettingsPageViewModel> logger)
    {
        _settingsService = settingsService;
        _filesService = filesService;
        _libraryContext = libraryContext;
        _recentContext = recentContext;
        _libraryCoordinator = libraryCoordinator;
        _metadataScrapeCoordinator = metadataScrapeCoordinator;
        _playbackProgressTracker = playbackProgressTracker;
        _discordPresenceService = discordPresenceService;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _storageDeviceRefreshTimer = _dispatcherQueue.CreateTimer();
        MusicLocations = new ObservableCollection<StorageFolder>();
        VideoLocations = new ObservableCollection<StorageFolder>();
        RemovableStorageFolders = new ObservableCollection<StorageFolder>();

        IEnumerable<Language> manifestLanguages = ApplicationLanguages.ManifestLanguages.Select(l => new Language(l));
        AvailableLanguages = manifestLanguages.Select(l => new LanguageInfo(l.NativeName, l.LanguageTag))
            .OrderBy(l => l.NativeName, StringComparer.CurrentCultureIgnoreCase)
            .Prepend(new LanguageInfo(string.Empty, string.Empty))
            .ToList();

        if (SystemInformation.IsXbox)
        {
            _portableStorageDeviceWatcher = DeviceInformation.CreateWatcher(DeviceClass.PortableStorageDevice);
            _portableStorageDeviceWatcher.Updated += OnPortableStorageDeviceChanged;
            _portableStorageDeviceWatcher.Removed += OnPortableStorageDeviceChanged;
            _portableStorageDeviceWatcher.Start();
        }

        Messenger.Register<SettingsChangedMessage>(this);
        Messenger.Register<DiscordStatusChangedMessage>(this);

        // Load values
        PlayerAutoResize = (int)_settingsService.PlayerAutoResize;
        PlayerRewindStep = _settingsService.PlayerRewindStep;
        PlayerFastForwardStep = _settingsService.PlayerFastForwardStep;
        PlayerGestureTap = _settingsService.PlayerGestureTap;
        PlayerGestureSwipeUp = _settingsService.PlayerGestureSwipeUp;
        PlayerGestureSwipeDown = _settingsService.PlayerGestureSwipeDown;
        PlayerGestureSwipeLeft = _settingsService.PlayerGestureSwipeLeft;
        PlayerGestureSwipeRight = _settingsService.PlayerGestureSwipeRight;
        PlayerGestureSlideVertical = _settingsService.PlayerGestureSlideVertical;
        PlayerGestureSlideHorizontal = _settingsService.PlayerGestureSlideHorizontal;
        PlayerGesturePressAndHold = _settingsService.PlayerGesturePressAndHold;
        PlayerShowControls = _settingsService.PlayerShowControls;
        PlayerShowChapters = _settingsService.PlayerShowChapters;
        PlayerControlsHideDelay = _settingsService.PlayerControlsHideDelay;
        SubtitleScale = _settingsService.SubtitleScale;
        UseIndexer = _settingsService.UseIndexer;
        ShowRecent = _settingsService.ShowRecent;
        PersistPlaybackPosition = _settingsService.PersistPlaybackPosition;
        Theme = ThemeOptionOrder.ToIndex(_settingsService.Theme);
        AccentMode = (int)_settingsService.AccentMode;
        CustomAccent = _settingsService.CustomAccent;
        TileSize = (int)_settingsService.TileSize;
        BackgroundGlow = _settingsService.BackgroundGlow;
        EnqueueAllFilesInFolder = _settingsService.EnqueueAllFilesInFolder;
        RestorePlaybackPosition = _settingsService.RestorePlaybackPosition;
        SearchRemovableStorage = _settingsService.SearchRemovableStorage;
        AdvancedMode = _settingsService.AdvancedMode;
        UseMultipleInstances = _settingsService.UseMultipleInstances;
        VideoUpscaling = (int)_settingsService.VideoUpscale;
        GlobalArguments = _settingsService.GlobalArguments;
        MetadataEnabled = _settingsService.MetadataEnabled;
        MetadataUseAniList = _settingsService.MetadataUseAniList;
        MetadataUseJikan = _settingsService.MetadataUseJikan;
        MetadataUseTmdb = _settingsService.MetadataUseTmdb;
        TmdbApiKey = _settingsService.TmdbApiKey;
        DiscordEnabled = _settingsService.DiscordEnabled;
        DiscordShowArtwork = _settingsService.DiscordShowArtwork;
        DiscordShowEpisodeTitle = _settingsService.DiscordShowEpisodeTitle;
        DiscordConnectionStatus = _discordPresenceService.Status;
        int maxVolume = _settingsService.MaxVolume;
        VolumeBoost = maxVolume switch
        {
            >= 200 => 3,
            >= 150 => 2,
            >= 125 => 1,
            _ => 0
        };

        string currentLanguage = ApplicationLanguages.PrimaryLanguageOverride;
        SelectedLanguage = AvailableLanguages.FindIndex(l => l.LanguageTag.Equals(currentLanguage));

        // Setting initial values for relaunch check
        _initialValues ??= new InitialValues(GlobalArguments, AdvancedMode, VideoUpscaling, SelectedLanguage, AccentMode, CustomAccent, _settingsService.Theme);
        CheckForRelaunch();
    }

    partial void OnThemeChanged(int value)
    {
        // A selector reports -1 while it has nothing selected. That is never a choice to save.
        if (value < 0) return;
        _settingsService.Theme = ThemeOptionOrder.FromIndex(value);
        Messenger.Send(new SettingsChangedMessage(nameof(Theme), typeof(SettingsPageViewModel)));
        CheckForRelaunch();
    }

    partial void OnAccentModeChanged(int value)
    {
        // A selector reports -1 while it has nothing selected. That is never a choice to save. Loading the page sets the
        // stored value, which is not a change either.
        if (value < 0 || (AccentOption)value == _settingsService.AccentMode) return;
        _settingsService.AccentMode = (AccentOption)value;
        Messenger.Send(new SettingsChangedMessage(nameof(ISettingsService.AccentMode), typeof(SettingsPageViewModel)));
        CheckForRelaunch();
    }

    partial void OnCustomAccentChanged(string value)
    {
        if (value == _settingsService.CustomAccent) return;
        _settingsService.CustomAccent = value;
        Messenger.Send(new SettingsChangedMessage(nameof(ISettingsService.CustomAccent), typeof(SettingsPageViewModel)));
        CheckForRelaunch();
    }

    partial void OnTileSizeChanged(int value)
    {
        if (value < 0) return;
        _settingsService.TileSize = (TileSizeOption)value;
        Messenger.Send(new SettingsChangedMessage(nameof(ISettingsService.TileSize), typeof(SettingsPageViewModel)));
    }

    partial void OnBackgroundGlowChanged(bool value)
    {
        _settingsService.BackgroundGlow = value;
        Messenger.Send(new SettingsChangedMessage(nameof(ISettingsService.BackgroundGlow), typeof(SettingsPageViewModel)));
    }

    /// <summary>Puts the accent, tile size and glow back to their defaults. The app theme is left as it is.</summary>
    [RelayCommand]
    private void ResetAppearance()
    {
        AccentMode = (int)AccentOption.Ember;
        CustomAccent = string.Empty;
        TileSize = (int)TileSizeOption.Medium;
        BackgroundGlow = true;
    }

    partial void OnSelectedLanguageChanged(int value)
    {
        if (value <= 0)
        {
            ApplicationLanguages.PrimaryLanguageOverride = string.Empty;
            CheckForRelaunch();
            return;
        }

        // If the value is out of bounds, do nothing
        if (value >= AvailableLanguages.Count) return;
        ApplicationLanguages.PrimaryLanguageOverride = AvailableLanguages[value].LanguageTag;
        CheckForRelaunch();
    }

    partial void OnPlayerAutoResizeChanged(int value)
    {
        _settingsService.PlayerAutoResize = (PlayerAutoResizeOption)value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerAutoResize), typeof(SettingsPageViewModel)));
    }

    /// <summary>Follows a change made with the player's slider while this page is open.</summary>
    public void Receive(SettingsChangedMessage message)
    {
        if (message.SettingsName == nameof(ISettingsService.SubtitleScale))
        {
            SubtitleScale = _settingsService.SubtitleScale;
        }
    }

    partial void OnSubtitleScaleChanged(double value)
    {
        // The setting already holds this value when it is being loaded or followed from elsewhere.
        int scale = SubtitleScaleRange.FromSlider(value);
        if (_settingsService.SubtitleScale == scale) return;

        _settingsService.SubtitleScale = scale;
        Messenger.Send(new SettingsChangedMessage(nameof(ISettingsService.SubtitleScale), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerRewindStepChanged(int value)
    {
        _settingsService.PlayerRewindStep = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerRewindStep), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerFastForwardStepChanged(int value)
    {
        _settingsService.PlayerFastForwardStep = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerFastForwardStep), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGestureTapChanged(PlaybackActionKind value)
    {
        _settingsService.PlayerGestureTap = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGestureTap), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGestureSwipeUpChanged(PlaybackActionKind value)
    {
        _settingsService.PlayerGestureSwipeUp = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGestureSwipeUp), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGestureSwipeDownChanged(PlaybackActionKind value)
    {
        _settingsService.PlayerGestureSwipeDown = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGestureSwipeDown), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGestureSwipeLeftChanged(PlaybackActionKind value)
    {
        _settingsService.PlayerGestureSwipeLeft = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGestureSwipeLeft), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGestureSwipeRightChanged(PlaybackActionKind value)
    {
        _settingsService.PlayerGestureSwipeRight = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGestureSwipeRight), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGestureSlideVerticalChanged(bool value)
    {
        _settingsService.PlayerGestureSlideVertical = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGestureSlideVertical), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGestureSlideHorizontalChanged(bool value)
    {
        _settingsService.PlayerGestureSlideHorizontal = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGestureSlideHorizontal), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerGesturePressAndHoldChanged(bool value)
    {
        _settingsService.PlayerGesturePressAndHold = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerGesturePressAndHold), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerShowControlsChanged(bool value)
    {
        _settingsService.PlayerShowControls = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerShowControls), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerShowChaptersChanged(bool value)
    {
        _settingsService.PlayerShowChapters = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerShowChapters), typeof(SettingsPageViewModel)));
    }

    partial void OnPlayerControlsHideDelayChanged(int value)
    {
        _settingsService.PlayerControlsHideDelay = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PlayerControlsHideDelay), typeof(SettingsPageViewModel)));
    }

    partial void OnUseIndexerChanged(bool value)
    {
        _settingsService.UseIndexer = value;
        Messenger.Send(new SettingsChangedMessage(nameof(UseIndexer), typeof(SettingsPageViewModel)));

        _dispatcherQueue.TryEnqueue(RefreshWatchersAsync);

        async void RefreshWatchersAsync()
        {
            try
            {
                await _libraryCoordinator.RefreshWatchersAsync();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to refresh library watchers after updating the indexer setting.");
            }
        }
    }

    partial void OnShowRecentChanged(bool value)
    {
        _settingsService.ShowRecent = value;
        if (!value)
        {
            _recentContext.ClearLoaded();
        }

        Messenger.Send(new SettingsChangedMessage(nameof(ShowRecent), typeof(SettingsPageViewModel)));
    }

    partial void OnEnqueueAllFilesInFolderChanged(bool value)
    {
        _settingsService.EnqueueAllFilesInFolder = value;
        Messenger.Send(new SettingsChangedMessage(nameof(EnqueueAllFilesInFolder), typeof(SettingsPageViewModel)));
    }

    partial void OnRestorePlaybackPositionChanged(bool value)
    {
        _settingsService.RestorePlaybackPosition = value;
        Messenger.Send(new SettingsChangedMessage(nameof(RestorePlaybackPosition), typeof(SettingsPageViewModel)));
    }

    async partial void OnSearchRemovableStorageChanged(bool value)
    {
        _settingsService.SearchRemovableStorage = value;
        Messenger.Send(new SettingsChangedMessage(nameof(SearchRemovableStorage), typeof(SettingsPageViewModel)));

        if (SystemInformation.IsXbox && RemovableStorageFolders.Count > 0)
        {
            await RefreshLibrariesAsync();
        }
    }

    partial void OnVolumeBoostChanged(int value)
    {
        _settingsService.MaxVolume = value switch
        {
            3 => 200,
            2 => 150,
            1 => 125,
            _ => 100
        };
        Messenger.Send(new SettingsChangedMessage(nameof(VolumeBoost), typeof(SettingsPageViewModel)));
    }

    partial void OnAdvancedModeChanged(bool value)
    {
        _settingsService.AdvancedMode = value;
        Messenger.Send(new SettingsChangedMessage(nameof(AdvancedMode), typeof(SettingsPageViewModel)));
        CheckForRelaunch();
    }

    partial void OnVideoUpscalingChanged(int value)
    {
        _settingsService.VideoUpscale = (VideoUpscaleOption)value;
        Messenger.Send(new SettingsChangedMessage(nameof(VideoUpscaling), typeof(SettingsPageViewModel)));
        CheckForRelaunch();
    }

    partial void OnUseMultipleInstancesChanged(bool value)
    {
        _settingsService.UseMultipleInstances = value;
        Messenger.Send(new SettingsChangedMessage(nameof(UseMultipleInstances), typeof(SettingsPageViewModel)));
    }

    partial void OnGlobalArgumentsChanged(string value)
    {
        // No need to broadcast SettingsChangedMessage for this option
        if (value != _settingsService.GlobalArguments)
        {
            _settingsService.GlobalArguments = value;
        }

        GlobalArguments = _settingsService.GlobalArguments;
        CheckForRelaunch();
    }

    partial void OnPersistPlaybackPositionChanged(bool value)
    {
        _settingsService.PersistPlaybackPosition = value;
        Messenger.Send(new SettingsChangedMessage(nameof(PersistPlaybackPosition), typeof(SettingsPageViewModel)));
    }

    // Each of these returns early while the constructor reads the setting in, which is not a change.
    partial void OnDiscordEnabledChanged(bool value)
    {
        if (value == _settingsService.DiscordEnabled) return;
        _settingsService.DiscordEnabled = value;
        _discordPresenceService.SetEnabled(value);
    }

    partial void OnDiscordShowArtworkChanged(bool value)
    {
        if (value == _settingsService.DiscordShowArtwork) return;
        _settingsService.DiscordShowArtwork = value;
        _discordPresenceService.Refresh();
    }

    partial void OnDiscordShowEpisodeTitleChanged(bool value)
    {
        if (value == _settingsService.DiscordShowEpisodeTitle) return;
        _settingsService.DiscordShowEpisodeTitle = value;
        _discordPresenceService.Refresh();
    }

    /// <summary>Follows the Discord helper's status, which arrives on a background thread.</summary>
    public void Receive(DiscordStatusChangedMessage message)
    {
        _dispatcherQueue.TryEnqueue(() => DiscordConnectionStatus = message.Value);
    }

    partial void OnMetadataEnabledChanged(bool value)
    {
        _settingsService.MetadataEnabled = value;
        Messenger.Send(new SettingsChangedMessage(nameof(MetadataEnabled), typeof(SettingsPageViewModel)));
    }

    partial void OnMetadataUseAniListChanged(bool value)
    {
        _settingsService.MetadataUseAniList = value;
        Messenger.Send(new SettingsChangedMessage(nameof(MetadataUseAniList), typeof(SettingsPageViewModel)));
    }

    partial void OnMetadataUseJikanChanged(bool value)
    {
        _settingsService.MetadataUseJikan = value;
        Messenger.Send(new SettingsChangedMessage(nameof(MetadataUseJikan), typeof(SettingsPageViewModel)));
    }

    partial void OnMetadataUseTmdbChanged(bool value)
    {
        _settingsService.MetadataUseTmdb = value;
        Messenger.Send(new SettingsChangedMessage(nameof(MetadataUseTmdb), typeof(SettingsPageViewModel)));
    }

    partial void OnTmdbApiKeyChanged(string value)
    {
        // Stored in unencrypted LocalSettings by design (a read-only TMDB key), but still never
        // logged and never included in an exception message - see SettingsService.TmdbApiKey.
        _settingsService.TmdbApiKey = value;
        Messenger.Send(new SettingsChangedMessage(nameof(TmdbApiKey), typeof(SettingsPageViewModel)));
    }

    [RelayCommand]
    private async Task RefreshLibrariesAsync()
    {
        await Task.WhenAll(RefreshMusicLibrary(), RefreshVideosLibrary());
    }

    [RelayCommand]
    private async Task AddVideosFolderAsync()
    {
        if (_videosLibrary == null) return;
        await _videosLibrary.RequestAddFolderAsync();
    }

    [RelayCommand]
    private async Task RemoveVideosFolderAsync(StorageFolder folder)
    {
        if (_videosLibrary == null) return;
        try
        {
            await _videosLibrary.RequestRemoveFolderAsync(folder);
        }
        catch (Exception)
        {
            // System.Exception: The remote procedure call was cancelled.
            // pass
        }
    }

    [RelayCommand]
    private async Task AddMusicFolderAsync()
    {
        if (_musicLibrary == null) return;
        await _musicLibrary.RequestAddFolderAsync();
    }

    [RelayCommand]
    private async Task RemoveMusicFolderAsync(StorageFolder folder)
    {
        if (_musicLibrary == null) return;
        try
        {
            await _musicLibrary.RequestRemoveFolderAsync(folder);
        }
        catch (Exception)
        {
            // System.Exception: The remote procedure call was cancelled.
            // pass
        }
    }

    [RelayCommand]
    private async Task ChangeFrameCaptureLocationAsync()
    {
        StorageFolder? folder = await _filesService.PickFolderAsync();
        if (folder is null) return;

        // Release the previous entry so the FutureAccessList (capped at 1000 items) doesn't accumulate stale folders.
        string oldToken = _settingsService.FrameCaptureFolderToken;
        if (!string.IsNullOrEmpty(oldToken) && StorageApplicationPermissions.FutureAccessList.ContainsItem(oldToken))
        {
            StorageApplicationPermissions.FutureAccessList.Remove(oldToken);
        }

        string newToken = StorageApplicationPermissions.FutureAccessList.Add(folder, "frame-capture");
        _settingsService.FrameCaptureFolderToken = newToken;
        FrameCaptureFolder = folder;
    }

    [RelayCommand]
    private async Task OpenFrameCaptureFolderAsync()
    {
        try
        {
            await LoadFrameCaptureFolderAsync();
            await Launcher.LaunchFolderAsync(FrameCaptureFolder);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to open the frame capture folder.");
        }
    }

    [RelayCommand]
    private void ClearRecentHistory()
    {
        _recentContext.Clear();
    }

    [RelayCommand]
    private async Task ClearPlaybackPositionHistoryAsync()
    {
        try
        {
            _playbackProgressTracker.ClearAll();
            await _playbackProgressTracker.SaveToDiskAsync();
        }
        catch (Exception)
        {
            // pass
        }
    }

    private bool CanScanLibraryMetadata() => MetadataEnabled && !IsScanningLibraryMetadata;

    [RelayCommand(CanExecute = nameof(CanScanLibraryMetadata))]
    private async Task ScanLibraryMetadataAsync()
    {
        // Nothing from this command may escape to the caller: it is invoked from a Button.Command,
        // and any unhandled exception on that path is unhandled on the UI thread with no crash log.
        IsScanningLibraryMetadata = true;
        MetadataScanProgress = 0;
        _metadataScanCts = new CancellationTokenSource();

        try
        {
            // The whole scan - per-folder looping, cache short-circuiting, provider fallback, the
            // inter-folder throttle, and (since Task 6) applying any scraped poster - lives in the
            // coordinator now. This command is just the UI-facing driver: it owns the progress
            // reporting and the cancellation token, nothing about the scan's own mechanics.
            await _metadataScrapeCoordinator.ScrapeLibraryAsync(
                new Progress<int>(value => MetadataScanProgress = value), _metadataScanCts.Token);
        }
        catch (OperationCanceledException)
        {
            // Navigating away (see OnNavigatedFrom) or app teardown cancelled the scan - nothing to
            // report.
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Online metadata library scan failed.");
        }
        finally
        {
            IsScanningLibraryMetadata = false;
            MetadataScanProgress = 0;
            _metadataScanCts?.Dispose();
            _metadataScanCts = null;
        }
    }

    public void OnNavigatedFrom()
    {
        if (SystemInformation.IsXbox)
            _portableStorageDeviceWatcher?.Stop();

        // A scan mid-flight when the user leaves the page should stop rather than keep running
        // (and reporting progress) against a view model nothing is observing anymore.
        _metadataScanCts?.Cancel();
    }

    public async Task LoadLibraryLocations()
    {
        if (_videosLibrary == null)
        {
            _videosLibrary = _libraryContext.VideosStorageLibrary;
            if (_videosLibrary != null)
            {
                _videosLibrary.DefinitionChanged += LibraryOnDefinitionChanged;
            }
        }

        if (_musicLibrary == null)
        {
            _musicLibrary = _libraryContext.MusicStorageLibrary;
            if (_musicLibrary != null)
            {
                _musicLibrary.DefinitionChanged += LibraryOnDefinitionChanged;
            }
        }

        UpdateLibraryLocations();
        await UpdateRemovableStorageFoldersAsync();
    }

    public async Task LoadFrameCaptureFolderAsync()
    {
        try
        {
            FrameCaptureFolder = await _filesService.GetFrameCaptureFolderAsync(_settingsService.FrameCaptureFolderToken);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load the frame capture folder.");
        }
    }

    private void LibraryOnDefinitionChanged(StorageLibrary sender, object args)
    {
        _dispatcherQueue.TryEnqueue(UpdateLibraryLocations);
    }

    private void OnPortableStorageDeviceChanged(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        async void RefreshAction() => await UpdateRemovableStorageFoldersAsync();
        _storageDeviceRefreshTimer.Debounce(RefreshAction, TimeSpan.FromMilliseconds(500));
    }

    private void UpdateLibraryLocations()
    {
        if (_videosLibrary != null)
        {
            VideoLocations.Clear();
            foreach (StorageFolder folder in _videosLibrary.Folders)
            {
                VideoLocations.Add(folder);
            }
        }

        if (_musicLibrary != null)
        {
            MusicLocations.Clear();

            foreach (StorageFolder folder in _musicLibrary.Folders)
            {
                MusicLocations.Add(folder);
            }
        }
    }

    private async Task UpdateRemovableStorageFoldersAsync()
    {
        if (SystemInformation.IsXbox)
        {
            RemovableStorageFolders.Clear();
            if (SystemInformation.IsKnownFolderRequestAccessSupported)
            {
                var accessStatus = await KnownFolders.RequestAccessAsync(KnownFolderId.RemovableDevices);
                if (accessStatus != KnownFoldersAccessStatus.Allowed)
                    return;
            }

            foreach (StorageFolder folder in await KnownFolders.RemovableDevices.GetFoldersAsync())
            {
                RemovableStorageFolders.Add(folder);
            }
        }
    }

    private async Task RefreshMusicLibrary()
    {
        try
        {
            await _libraryCoordinator.FetchMusicAsync(false);
        }
        catch (UnauthorizedAccessException)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.MusicLibraryAccessDenied));
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
            _logger.LogError(e, "Failed to refresh the music library from settings.");
        }
    }

    private async Task RefreshVideosLibrary()
    {
        try
        {
            await _libraryCoordinator.FetchVideosAsync(false);
        }
        catch (UnauthorizedAccessException)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.VideosLibraryAccessDenied));
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
            _logger.LogError(e, "Failed to refresh the videos library from settings.");
        }
    }

    private void CheckForRelaunch()
    {
        if (_initialValues == null) return;

        // Check if upscaling mode has been changed
        bool upscalingChanged = _initialValues.VideoUpscaling != VideoUpscaling;

        // Check if app language has been changed
        bool languageChanged = _initialValues.Language != SelectedLanguage;

        // Check if global arguments have been changed
        bool argsChanged = _initialValues.GlobalArguments != _settingsService.GlobalArguments;

        // Check if advanced mode has been changed
        bool modeChanged = _initialValues.AdvancedMode != AdvancedMode;

        // Check if there are any global arguments set
        bool hasArgs = _settingsService.GlobalArguments.Length > 0;

        // Check if advanced mode is on, and if global arguments are set
        bool whenOn = modeChanged && AdvancedMode && hasArgs;

        // Check if advanced mode is off, and if global arguments are set or have been removed
        bool whenOff = modeChanged && !AdvancedMode && ((!hasArgs && argsChanged) || hasArgs);

        // Require relaunch when advanced mode is on and global arguments have been changed
        bool whenOnAndChanged = AdvancedMode && argsChanged;

        // WinUI's controls keep the accent they started with, so only a restart finishes an accent change
        bool accentChanged = _initialValues.AccentMode != AccentMode ||
                             (AccentMode == (int)AccentOption.Custom && _initialValues.CustomAccent != CustomAccent);

        // Ultra dark's colours are written at start-up, so only a restart moves into or out of it
        bool ultraDarkChanged = (_initialValues.Theme == ThemeOption.UltraDark) != (_settingsService.Theme == ThemeOption.UltraDark);

        // Combine everything
        IsRelaunchRequired = upscalingChanged || languageChanged || whenOn || whenOff || whenOnAndChanged || accentChanged || ultraDarkChanged;
    }
}
