using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;

namespace Screenbox.Core.ViewModels;

public sealed partial class PlayQueuePageViewModel : ObservableRecipient
{
    private readonly IFilesService _filesService;
    private readonly IInAppPickerService _inAppPickerService;
    private readonly IPlayQueueCoordinator _coordinator;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly IQueueService _queueService;

    public PlayQueuePageViewModel(
        IFilesService filesService,
        IInAppPickerService inAppPickerService,
        IPlayQueueCoordinator coordinator,
        MediaViewModelFactory mediaFactory,
        IQueueService queueService)
    {
        _filesService = filesService;
        _inAppPickerService = inAppPickerService;
        _coordinator = coordinator;
        _mediaFactory = mediaFactory;
        _queueService = queueService;
    }

    [RelayCommand]
    private void AddUrl(Uri? uri)
    {
        if (uri is null) return;
        Messenger.Send(new PlayMediaMessage(_mediaFactory.Create(uri)));
    }

    /// <summary>
    /// Opens a folder picker and queues all supported media files in the selected folder.
    /// </summary>
    [RelayCommand]
    private async Task AddFolderAsync()
    {
        try
        {
            InAppPickerResult? result = await _inAppPickerService.PickFolderAsync();
            if (result is null) return;

            if (result.Folder is { } folder)
            {
                IReadOnlyList<IStorageItem> items = await _filesService.GetSupportedItems(folder).GetItemsAsync();
                var playlist = await _queueService.TryParseQueueAsync(items);
                if (playlist?.Items.Count > 0)
                {
                    _coordinator.Enqueue(playlist.Items);
                }

                return;
            }

            if (result.NetworkEntries.Count > 0)
            {
                var extraItems = new List<QueueItemViewModel>(result.NetworkEntries.Count);
                foreach (BrowseEntry entry in result.NetworkEntries)
                {
                    if (!entry.IsPlayable)
                    {
                        continue;
                    }

                    MediaViewModel? vm = entry.File is not null
                        ? _mediaFactory.GetOrCreate(entry.File)
                        : entry.Uri is not null
                            ? _mediaFactory.GetOrCreate(entry.Uri)
                            : null;
                    if (vm is null)
                    {
                        continue;
                    }

                    if (entry.Uri is not null && !string.IsNullOrWhiteSpace(entry.Name))
                    {
                        vm.Name = entry.Name;
                    }

                    extraItems.Add(new QueueItemViewModel(vm));
                }

                if (extraItems.Count > 0)
                {
                    _coordinator.Enqueue(extraItems);
                }
            }
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FileOpenFailed, message: e.Message));
        }
    }
}
