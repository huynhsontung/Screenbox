using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using LibVLCSharp.Shared;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Dialogs;
using Windows.ApplicationModel.Core;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Services;

/// <summary>
/// Provides VLC dialog handler setup for media playback.
/// Handles VLC-specific dialogs by showing XAML dialogs on the UI thread and dispatching notifications via messaging.
/// </summary>
public sealed class VlcDialogService : IVlcDialogService
{
    private readonly ILogger<VlcDialogService> _logger;
    private string? _progressTitle;

    public VlcDialogService(ILogger<VlcDialogService> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    public void SetVlcDialogHandlers(LibVLC libVlc)
    {
        if (libVlc.DialogHandlersSet)
        {
            libVlc.UnsetDialogHandlers();
        }

        libVlc.SetDialogHandlers(DisplayErrorMessage, DisplayLoginDialog, DisplayQuestionDialog, DisplayProgress, UpdateProgress);
    }

    private Task DisplayErrorMessage(string? title, string? text)
    {
        return Task.Run(() =>
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                NotificationLevel.Error,
                NotificationKind.None,
                title: title ?? string.Empty,
                message: text ?? string.Empty)));
    }

    private Task DisplayProgress(Dialog dialog, string? title, string? text, bool indeterminate, float position, string? cancelText, CancellationToken token)
    {
        return Task.Run(() =>
        {
            if (!token.IsCancellationRequested)
                _progressTitle = title;
        }, token);
    }

    private Task UpdateProgress(Dialog dialog, float position, string? text) =>
        DisplayProgress(dialog, _progressTitle, text, false, position, null, CancellationToken.None);

    private async Task DisplayLoginDialog(Dialog dialog, string? title, string? text, string? defaultUsername, bool askStore, CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return;
        }

        VlcLoginCredentials? credentials;
        try
        {
            credentials = await CoreApplication.MainView.DispatcherQueue
                .EnqueueAsync(() => VLCLoginDialog.GetCredentialsAsync(title, text, defaultUsername, askStore, token))
                .ConfigureAwait(false);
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
                TryDismissDialog(dialog);
            }

            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        if (credentials is { } login)
        {
            dialog.PostLogin(login.Username, login.Password, login.StoreCredential);
        }
        else
        {
            dialog.Dismiss();
        }
    }

    private async Task DisplayQuestionDialog(Dialog dialog, string? title, string? text, DialogQuestionType type, string? cancelText,
        string? firstActionText, string? secondActionText, CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return;
        }

        ContentDialogResult dialogResult;
        try
        {
            dialogResult = await CoreApplication.MainView.DispatcherQueue
                .EnqueueAsync(() =>
                {
                    if (token.IsCancellationRequested)
                    {
                        return Task.FromCanceled<ContentDialogResult>(token);
                    }

                    return new ContentDialog
                    {
                        Title = title,
                        Content = text,
                        CloseButtonText = cancelText,
                        PrimaryButtonText = firstActionText,
                        SecondaryButtonText = secondActionText,
                        DefaultButton = ContentDialogButton.None
                    }.ShowAsync().AsTask(token);
                })
                .ConfigureAwait(false);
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
                TryDismissDialog(dialog);
            }

            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        switch (dialogResult)
        {
            case ContentDialogResult.Primary:
                dialog.PostAction(1);
                break;
            case ContentDialogResult.Secondary:
                dialog.PostAction(2);
                break;
            default:
                dialog.Dismiss();
                break;
        }
    }

    private void TryDismissDialog(Dialog dialog)
    {
        try
        {
            dialog.Dismiss();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to dismiss VLC dialog.");
        }
    }
}
