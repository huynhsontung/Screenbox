using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Lively.Models;
using Screenbox.Lively.Services;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Lively.ViewModels;

// Copyright (c) Dani John
// Licensed under the GNU General Public License v3.0.
// See the LICENSE file in the project root for more information.
// Source: https://github.com/rocksdanister/lively
public sealed partial class LivelyWallpaperSelectorViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<LivelyWallpaperModel?>>
{
    private const string DefaultPreviewPath = "ms-appx:///Assets/DefaultAudioVisual.png";

    public ObservableCollection<LivelyWallpaperModel> Visualizers { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedRecipients]
    public partial LivelyWallpaperModel? SelectedVisualizer { get; set; }

    private readonly LivelyWallpaperModel _default = new()
    {
        IsPreset = true,
        Path = string.Empty,
        PreviewPath = DefaultPreviewPath,
        Model = new LivelyInfoModel { Title = "" }
    };

    private readonly ILivelyWallpaperService _wallpaperService;
    private readonly IFilesService _filesService;
    private readonly PlayerSettingsContext _playerSettings;
    private readonly IPlatformInfoService _platformInfo;
    private readonly DispatcherQueue _dispatcherQueue;

    /// <summary>
    /// Initializes a new instance of the <see cref="LivelyWallpaperSelectorViewModel"/> class.
    /// </summary>
    public LivelyWallpaperSelectorViewModel(ILivelyWallpaperService wallpaperService, IFilesService filesService, PlayerSettingsContext playerSettings, IPlatformInfoService platformInfo)
    {
        _wallpaperService = wallpaperService;
        _filesService = filesService;
        _playerSettings = playerSettings;
        _platformInfo = platformInfo;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        Messenger.Register<PropertyChangedMessage<LivelyWallpaperModel?>>(this);
    }

    public async Task InitializeVisualizers()
    {
        if (Visualizers.Count > 0) return;
        await LoadVisualizers();
    }

    public async Task LoadVisualizers()
    {
        var availableVisualizers = await _wallpaperService.GetAvailableVisualizersAsync();
        availableVisualizers.Insert(0, _default);
        Visualizers.SyncItems(availableVisualizers);

        SelectedVisualizer =
            Visualizers.FirstOrDefault(visualizer => string.Equals(visualizer.Path,
                _playerSettings.LivelyActivePath, StringComparison.OrdinalIgnoreCase)) ??
            Visualizers[0];
    }

    public void Receive(PropertyChangedMessage<LivelyWallpaperModel?> message)
    {
        _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => SelectedVisualizer = message.NewValue);
    }

    partial void OnSelectedVisualizerChanged(LivelyWallpaperModel? value)
    {
        // Ignore null value. Null is only a temporary value
        if (value == null) return;
        _playerSettings.LivelyActivePath = value.Path;
        Messenger.Send(new VisualizerChangedMessage(value.Path));
    }

    [RelayCommand]
    private async Task OpenWallpaperLocation(LivelyWallpaperModel model)
    {
        if (_platformInfo.IsXbox) return;

        try
        {
            var folder = await StorageFolder.GetFolderFromPathAsync(model.Path);
            if (folder is not null)
                await Launcher.LaunchFolderAsync(folder);
        }
        catch
        {
            // Optional: Show error msg.
        }
    }

    [RelayCommand]
    private async Task BrowseVisualizer()
    {
        if (_platformInfo.IsXbox) return;

        IReadOnlyList<StorageFile>? files = await _filesService.PickMultipleFilesAsync(".zip");
        if (files is null || files.Count == 0)
            return;

        if (files.Count > 1)
        {
            foreach (var file in files)
                await InstallVisualizer(file);
        }
        else
        {
            // Optional: Ask for user confirmation before install.
            var model = await InstallVisualizer(files[0]);
            if (model is not null)
                SelectedVisualizer = model;
        }
    }

    private async Task<LivelyWallpaperModel?> InstallVisualizer(StorageFile wallpaperFile)
    {
        var wallpaperModel = await _wallpaperService.InstallVisualizerAsync(wallpaperFile);
        if (wallpaperModel != null) Visualizers.Add(wallpaperModel);
        return wallpaperModel;
    }

    private bool CanDeleteVisualizer(LivelyWallpaperModel? visualizer) => visualizer is { IsPreset: false };

    [RelayCommand(CanExecute = nameof(CanDeleteVisualizer))]
    private async Task DeleteVisualizer(LivelyWallpaperModel? visualizer)
    {
        if (visualizer is null || visualizer.IsPreset)
            return;

        if (SelectedVisualizer == visualizer)
            SelectedVisualizer = Visualizers.FirstOrDefault();
        Visualizers.Remove(visualizer);

        try
        {
            var folder = await StorageFolder.GetFolderFromPathAsync(visualizer.Path);
            await folder.DeleteAsync();
        }
        catch (Exception)
        {
            // Show error.
        }
    }
}
