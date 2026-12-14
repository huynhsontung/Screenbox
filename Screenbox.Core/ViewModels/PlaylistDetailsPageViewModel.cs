using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class PlaylistDetailsPageViewModel : ObservableRecipient
{
    [ObservableProperty]
    public partial PlaylistViewModel? Source { get; set; }

    [ObservableProperty]
    public partial PlaylistItemViewModel? ContextItem { get; set; }

    [ObservableProperty]
    public partial PlaylistItemViewModel? FirstItem { get; set; }

    private readonly IInAppPickerService _inAppPickerService;
    private readonly ISourceMetadataService _sourceMetadataService;
    private readonly IPlaylistService _playlistService;
    private readonly IQueueService _queueService;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly DispatcherQueueTimer _commandRefreshTimer;

    public PlaylistDetailsPageViewModel(
        IInAppPickerService inAppPickerService,
        ISourceMetadataService sourceMetadataService,
        IPlaylistService playlistService,
        IQueueService queueService,
        MediaViewModelFactory mediaFactory,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        _inAppPickerService = inAppPickerService;
        _sourceMetadataService = sourceMetadataService;
        _playlistService = playlistService;
        _queueService = queueService;
        _mediaFactory = mediaFactory;
        _commandRefreshTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
    }

    public void OnNavigatedTo(object? parameter)
    {
        if (Source is not null)
        {
            Source.Items.CollectionChanged -= SourceItems_CollectionChanged;
        }

        Source = parameter switch
        {
            NavigationMetadata { Parameter: PlaylistViewModel source } => source,
            PlaylistViewModel source => source,
            _ => throw new ArgumentException("Navigation parameter is not a playlist")
        };

        if (Source is not null)
        {
            Source.Items.CollectionChanged += SourceItems_CollectionChanged;
            _ = Source.LoadThumbnailAsync();
        }

        FirstItem = Source?.Items.FirstOrDefault();
    }

    private void SourceItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        FirstItem = Source?.Items.FirstOrDefault();
        _commandRefreshTimer.Debounce(() =>
        {
            PlayCommand.NotifyCanExecuteChanged();
            ShuffleAndPlayCommand.NotifyCanExecuteChanged();
        }, TimeSpan.FromMilliseconds(50));
    }

    private static bool NotNull(PlaylistItemViewModel? item) => item is not null;

    private static bool NotEmpty(PlaylistViewModel? playlist) => playlist?.ItemsCount > 0;

    [RelayCommand(CanExecute = nameof(NotNull))]
    private void Play(PlaylistItemViewModel? item)
    {
        if (Source is null || item is null) return;
        int startIndex = Source.Items.IndexOf(item);
        if (startIndex < 0) startIndex = 0;

        var queue = new QueueSession(startIndex, Source.Items.Select(i => i.Media).ToList(), origin: QueueOrigin.ForPlaylist(Source));
        Messenger.Send(new SetQueueMessage(queue, true));
    }

    [RelayCommand(CanExecute = nameof(NotEmpty))]
    private void ShuffleAndPlay(PlaylistViewModel? playlist)
    {
        if (playlist is null || playlist.Items.Count == 0) return;
        Messenger.SendShuffleAndPlay(playlist.Items.Select(item => item.Media).ToList(), QueueOrigin.ForPlaylist(playlist));
    }

    [RelayCommand(CanExecute = nameof(NotNull))]
    private async Task Remove(PlaylistItemViewModel? item)
    {
        if (Source is null || item is null) return;
        Source.Items.Remove(item);
        await Source.SaveAsync();
    }

    [RelayCommand]
    private async Task AddFilesAsync()
    {
        if (Source == null) return;

        try
        {
            InAppPickerResult? result = await _inAppPickerService.PickMultipleFilesAsync();
            if (result is null || !result.HasItems) return;

            List<MediaViewModel> fileItems = result.Files.Where(f => f.IsSupported()).Select(_mediaFactory.GetOrCreate).ToList();
            if (fileItems.Count > 0)
            {
                await Task.WhenAll(fileItems.Select(m => m.LoadDetailsAsync(_sourceMetadataService)));
            }

            var allItems = new List<MediaViewModel>(fileItems.Count + result.MediaItems.Count + result.NetworkEntries.Count);
            allItems.AddRange(fileItems);
            allItems.AddRange(result.MediaItems);

            foreach (BrowseEntry entry in result.NetworkEntries)
            {
                if (entry.File is not null)
                {
                    allItems.Add(_mediaFactory.GetOrCreate(entry.File));
                }
                else if (entry.Uri is not null)
                {
                    MediaViewModel vm = _mediaFactory.GetOrCreate(entry.Uri);
                    if (!string.IsNullOrWhiteSpace(entry.Name))
                    {
                        vm.Name = entry.Name;
                    }

                    allItems.Add(vm);
                }
            }

            if (allItems.Count == 0) return;

            await Source.AddItemsAsync(allItems);
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FileOpenFailed, message: e.Message));
        }
    }

    public async Task AddDroppedItemsAsync(IReadOnlyList<IStorageItem> items, int insertIndex)
    {
        if (Source is null) return;

        var queue = await _queueService.TryParseQueueAsync(items);
        if (queue?.Items.Count > 0)
        {
            await Source.AddItemsAtIndexAsync(queue.Items.Select(item => item.Media).ToList(), insertIndex);
        }
    }

    public async Task ExportPlaylistAsync(string playlistFileDisplayName = "M3U8")
    {
        if (Source == null) return;

        try
        {
            InAppPickerResult? result = await _inAppPickerService.PickSavePlaylistAsync(Source.Name, playlistFileDisplayName);
            if (result is null) return;

            StorageFile? file = result.SaveFile;
            if (file is null && result.ExportTargetFolder is not null && !string.IsNullOrWhiteSpace(result.ExportFileName))
            {
                file = await result.ExportTargetFolder.CreateFileAsync(
                    result.ExportFileName,
                    CreationCollisionOption.ReplaceExisting);
            }

            if (file is null) return;

            await _playlistService.ExportPlaylistItemsAsync(Source.Items.Select(item => item.Media).ToList(), file);
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
        }
    }

    public async Task<bool> DeletePlaylistAsync()
    {
        if (Source == null) return false;

        string playlistName = Source.Name;
        await _playlistService.DeletePlaylistAsync(Source.Id);
        Messenger.Send(new NotificationMessage(NotificationLevel.Success, NotificationKind.PlaylistDeleted, title: playlistName));
        return true;
    }

    public async Task RenamePlaylistAsync(string newDisplayName)
    {
        if (Source == null) return;
        await Source.RenameAsync(newDisplayName);
        Messenger.Send(new NotificationMessage(NotificationLevel.Success, NotificationKind.PlaylistRenamed, title: newDisplayName));
    }
}
