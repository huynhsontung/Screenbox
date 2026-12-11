using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Messages;

public sealed class PlayMediaMessage : ValueChangedMessage<MediaViewModel>
{
    public bool Existing { get; }

    public QueueItemViewModel? QueueItem { get; }

    public PlayMediaMessage(MediaViewModel value, bool existing = false) : base(value)
    {
        Existing = existing;
    }

    public PlayMediaMessage(QueueItemViewModel existingItem) : base(existingItem.Media)
    {
        Existing = true;
        QueueItem = existingItem;
    }
}
