using System.Threading;
using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Screenbox.Core.Messages;

/// <summary>
/// Represents the user's response to a <see cref="QuestionDialogRequestMessage"/>.
/// </summary>
public enum QuestionDialogResult
{
    None = 0,
    Primary = 1,
    Secondary = 2
}

/// <summary>
/// Requests the view layer to display a question dialog and return the user's selection.
/// </summary>
public sealed class QuestionDialogRequestMessage : AsyncRequestMessage<QuestionDialogResult>
{
    public string? Title { get; }

    public string? Text { get; }

    public string? CancelText { get; }

    public string? PrimaryActionText { get; }

    public string? SecondaryActionText { get; }

    public CancellationToken CancellationToken { get; }

    public QuestionDialogRequestMessage(
        string? title,
        string? text,
        string? cancelText,
        string? primaryActionText,
        string? secondaryActionText,
        CancellationToken cancellationToken = default)
    {
        Title = title;
        Text = text;
        CancelText = cancelText;
        PrimaryActionText = primaryActionText;
        SecondaryActionText = secondaryActionText;
        CancellationToken = cancellationToken;
    }
}
