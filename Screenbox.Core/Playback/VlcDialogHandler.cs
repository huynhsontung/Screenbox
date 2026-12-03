using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using LibVLCSharp.Shared;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;

namespace Screenbox.Core.Playback;

/// <summary>
/// Bridges LibVLC native dialog callbacks to engine-agnostic messenger requests and notifications.
/// </summary>
public sealed class VlcDialogHandler
{
    private readonly IMessenger _messenger;
    private readonly ILogger _logger;

    public VlcDialogHandler(IMessenger messenger, ILogger logger)
    {
        _messenger = messenger;
        _logger = logger;
    }

    /// <summary>
    /// Registers dialog callbacks on the specified <see cref="LibVLC"/> instance.
    /// </summary>
    public void Attach(LibVLC libVlc)
    {
        if (libVlc.DialogHandlersSet)
        {
            libVlc.UnsetDialogHandlers();
        }

        libVlc.SetDialogHandlers(
            DisplayErrorMessage,
            DisplayLoginDialog,
            DisplayQuestionDialog,
            DisplayProgress,
            UpdateProgress);
    }

    /// <summary>
    /// Publishes an error notification for a LibVLC error dialog callback.
    /// </summary>
    public Task HandleErrorAsync(string? title, string? text)
    {
        return Task.Run(() =>
            _messenger.Send(new NotificationMessage(
                NotificationLevel.Error,
                NotificationKind.None,
                title: title ?? string.Empty,
                message: text ?? string.Empty)));
    }

    /// <summary>
    /// Requests login credentials from the view layer and invokes the appropriate LibVLC response callback.
    /// </summary>
    public async Task HandleLoginAsync(
        string? title,
        string? text,
        string? defaultUsername,
        bool askStore,
        Action<string?, string, bool> postLogin,
        Action dismiss,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return;
        }

        LoginDialogResult? credentials;
        try
        {
            LoginDialogRequestMessage request = _messenger.Send(
                new LoginDialogRequestMessage(title, text, defaultUsername, askStore, token));
            if (!request.HasReceivedResponse)
            {
                TryDismiss(dismiss);
                return;
            }

            credentials = await request.Response.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to display VLC login dialog.");
            if (!token.IsCancellationRequested)
            {
                TryDismiss(dismiss);
            }

            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        if (credentials is { } login)
        {
            postLogin(login.Username, login.Password, login.StoreCredential);
        }
        else
        {
            TryDismiss(dismiss);
        }
    }

    /// <summary>
    /// Requests a question dialog response from the view layer and invokes the appropriate LibVLC response callback.
    /// </summary>
    public async Task HandleQuestionAsync(
        string? title,
        string? text,
        string? cancelText,
        string? firstActionText,
        string? secondActionText,
        Action<int> postAction,
        Action dismiss,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return;
        }

        QuestionDialogResult dialogResult;
        try
        {
            QuestionDialogRequestMessage request = _messenger.Send(
                new QuestionDialogRequestMessage(title, text, cancelText, firstActionText, secondActionText, token));
            if (!request.HasReceivedResponse)
            {
                TryDismiss(dismiss);
                return;
            }

            dialogResult = await request.Response.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to display VLC question dialog.");
            if (!token.IsCancellationRequested)
            {
                TryDismiss(dismiss);
            }

            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        switch (dialogResult)
        {
            case QuestionDialogResult.Primary:
                postAction(1);
                break;
            case QuestionDialogResult.Secondary:
                postAction(2);
                break;
            default:
                TryDismiss(dismiss);
                break;
        }
    }

    private Task DisplayErrorMessage(string? title, string? text) =>
        HandleErrorAsync(title, text);

    private Task DisplayLoginDialog(Dialog dialog, string? title, string? text, string? defaultUsername, bool askStore, CancellationToken token) =>
        HandleLoginAsync(
            title,
            text,
            defaultUsername,
            askStore,
            (username, password, store) => dialog.PostLogin(username, password, store),
            () => dialog.Dismiss(),
            token);

    private Task DisplayQuestionDialog(Dialog dialog, string? title, string? text, DialogQuestionType type, string? cancelText,
        string? firstActionText, string? secondActionText, CancellationToken token) =>
        HandleQuestionAsync(
            title,
            text,
            cancelText,
            firstActionText,
            secondActionText,
            action => dialog.PostAction(action),
            () => dialog.Dismiss(),
            token);

    private static Task DisplayProgress(Dialog dialog, string? title, string? text, bool indeterminate, float position, string? cancelText, CancellationToken token) =>
        Task.CompletedTask;

    private static Task UpdateProgress(Dialog dialog, float position, string? text) =>
        Task.CompletedTask;

    private void TryDismiss(Action dismiss)
    {
        try
        {
            dismiss();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to dismiss VLC dialog.");
        }
    }
}
