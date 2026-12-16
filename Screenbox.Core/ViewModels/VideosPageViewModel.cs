using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class VideosPageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<VideosLibrary>>,
    IRecipient<PropertyChangedMessage<bool>>
{
    [ObservableProperty] public partial bool HasVideos { get; set; }

    /// <summary>Gets a value indicating whether the Videos library is available, used to enable the add-folder command.</summary>
    public bool HasLibrary => _libraryContext.VideosStorageLibrary != null;

    private readonly LibraryContext _libraryContext;
    private readonly DispatcherQueue _dispatcherQueue;

    public VideosPageViewModel(LibraryContext libraryContext)
    {
        _libraryContext = libraryContext;
        HasVideos = true;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        Messenger.Register<PropertyChangedMessage<VideosLibrary>>(this);
        Messenger.Register<PropertyChangedMessage<bool>>(this);
    }

    public void Receive(PropertyChangedMessage<VideosLibrary> message)
    {
        _dispatcherQueue.TryEnqueue(UpdateVideos);
    }

    public void Receive(PropertyChangedMessage<bool> message)
    {
        // A scan that fails ends without a new library to announce.
        if (message.PropertyName == nameof(LibraryContext.IsLoadingVideos)) _dispatcherQueue.TryEnqueue(UpdateVideos);
    }

    public void UpdateVideos()
    {
        HasVideos = _libraryContext.Videos.Videos.Count > 0 || _libraryContext.IsLoadingVideos;
        AddFolderCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Requests adding a new folder to the Videos library.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasLibrary))]
    private async Task AddFolderAsync()
    {
        try
        {
            await _libraryContext.VideosStorageLibrary?.RequestAddFolderAsync();
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FolderAddFailed, message: e.Message));
        }
    }
}
