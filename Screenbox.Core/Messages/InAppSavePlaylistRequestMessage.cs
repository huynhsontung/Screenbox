using System.Threading;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Models;

namespace Screenbox.Core.Messages;

/// <summary>
/// Requests the view layer to present the dedicated in-app playlist save/export dialog
/// and return the selected target folder and filename, or <see langword="null"/> if canceled.
/// </summary>
public sealed class InAppSavePlaylistRequestMessage : AsyncRequestMessage<InAppPickerResult?>
{
    public InAppPickerRequest Request { get; }

    public CancellationToken CancellationToken { get; }

    public InAppSavePlaylistRequestMessage(InAppPickerRequest request, CancellationToken cancellationToken = default)
    {
        Request = request;
        CancellationToken = cancellationToken;
    }
}
