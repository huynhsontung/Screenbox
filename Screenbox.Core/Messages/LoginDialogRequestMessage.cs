using System.Threading;
using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Screenbox.Core.Messages;

/// <summary>
/// Represents credentials submitted in response to a <see cref="LoginDialogRequestMessage"/>.
/// </summary>
public readonly record struct LoginDialogResult(string? Username, string Password, bool StoreCredential);

/// <summary>
/// Requests the view layer to display a login dialog and return the entered credentials,
/// or <see langword="null"/> if the dialog was dismissed.
/// </summary>
public sealed class LoginDialogRequestMessage : AsyncRequestMessage<LoginDialogResult?>
{
    public string? Title { get; }

    public string? Text { get; }

    public string? DefaultUsername { get; }

    public bool AskStoreCredential { get; }

    public CancellationToken CancellationToken { get; }

    public LoginDialogRequestMessage(
        string? title,
        string? text,
        string? defaultUsername,
        bool askStoreCredential,
        CancellationToken cancellationToken = default)
    {
        Title = title;
        Text = text;
        DefaultUsername = defaultUsername;
        AskStoreCredential = askStoreCredential;
        CancellationToken = cancellationToken;
    }
}
