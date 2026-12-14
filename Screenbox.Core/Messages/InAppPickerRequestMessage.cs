using System.Threading;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Models;

namespace Screenbox.Core.Messages;

/// <summary>
/// Requests the view layer to present the dedicated in-app media/source picker dialog
/// and return the selected items, or <see langword="null"/> if canceled.
/// </summary>
public sealed class InAppPickerRequestMessage : AsyncRequestMessage<InAppPickerResult?>
{
    public InAppPickerRequest Request { get; }

    public CancellationToken CancellationToken { get; }

    public InAppPickerRequestMessage(InAppPickerRequest request, CancellationToken cancellationToken = default)
    {
        Request = request;
        CancellationToken = cancellationToken;
    }
}
