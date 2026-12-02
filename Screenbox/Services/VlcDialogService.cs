using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using LibVLCSharp.Shared;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Dialogs;
using Windows.ApplicationModel.Core;
using Windows.Foundation;
using Windows.System;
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

        LoginDialogResult dialogResult;
        try
        {
            dialogResult = await ShowDialogOnUiThreadAsync(
                () => new VLCLoginDialog
                {
                    Title = title ?? string.Empty,
                    Text = text,
                    Username = defaultUsername,
                    AskStoreCredential = askStore,
                    DefaultButton = ContentDialogButton.Primary
                },
                (contentDialog, result) =>
                {
                    var loginDialog = (VLCLoginDialog)contentDialog;
                    return new LoginDialogResult(
                        result,
                        loginDialog.Username,
                        loginDialog.Password,
                        loginDialog.StoreCredential);
                },
                token);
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

        if (dialogResult.Result == ContentDialogResult.Primary)
        {
            dialog.PostLogin(dialogResult.Username, dialogResult.Password, dialogResult.StoreCredential);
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
            dialogResult = await ShowDialogOnUiThreadAsync(
                () => new ContentDialog
                {
                    Title = title,
                    Content = text,
                    CloseButtonText = cancelText,
                    PrimaryButtonText = firstActionText,
                    SecondaryButtonText = secondActionText,
                    DefaultButton = ContentDialogButton.None
                },
                (_, result) => result,
                token);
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

    /// <summary>
    /// Marshals XAML <see cref="ContentDialog"/> creation, display, and result extraction onto the UI thread.
    /// LibVLC invokes dialog callbacks on native background threads, so XAML objects and dependency properties
    /// must be accessed via the main view's <see cref="DispatcherQueue"/> using synchronous enqueue callbacks.
    /// </summary>
    private static Task<T> ShowDialogOnUiThreadAsync<T>(
        Func<ContentDialog> createDialog,
        Func<ContentDialog, ContentDialogResult, T> extractResult,
        CancellationToken token)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (token.IsCancellationRequested)
        {
            tcs.TrySetCanceled(token);
            return tcs.Task;
        }

        DispatcherQueue dispatcherQueue = CoreApplication.MainView.DispatcherQueue;
        bool enqueued = dispatcherQueue.TryEnqueue(() =>
        {
            if (token.IsCancellationRequested)
            {
                tcs.TrySetCanceled(token);
                return;
            }

            ContentDialog contentDialog;
            IAsyncOperation<ContentDialogResult> showOperation;
            try
            {
                contentDialog = createDialog();
                showOperation = contentDialog.ShowAsync();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
                return;
            }

            CancellationTokenRegistration registration = token.Register(() =>
            {
                dispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        contentDialog.Hide();
                    }
                    catch (Exception)
                    {
                        // Ignore errors when hiding an already closed or unavailable dialog.
                    }
                });
            });

            showOperation.Completed = (operation, status) =>
            {
                registration.Dispose();

                if (status == AsyncStatus.Completed)
                {
                    bool resultEnqueued = dispatcherQueue.TryExecuteOrEnqueue(() =>
                    {
                        try
                        {
                            ContentDialogResult result = operation.GetResults();
                            tcs.TrySetResult(extractResult(contentDialog, result));
                        }
                        catch (Exception ex)
                        {
                            tcs.TrySetException(ex);
                        }
                    });

                    if (!resultEnqueued)
                    {
                        tcs.TrySetException(new InvalidOperationException("Failed to extract dialog result on the UI thread."));
                    }
                }
                else if (status == AsyncStatus.Canceled)
                {
                    tcs.TrySetCanceled(token);
                }
                else
                {
                    tcs.TrySetException(operation.ErrorCode ?? new InvalidOperationException("Dialog operation failed."));
                }
            };
        });

        if (!enqueued)
        {
            tcs.TrySetException(new InvalidOperationException("Failed to enqueue dialog onto the UI dispatcher queue."));
        }

        return tcs.Task;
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

    private readonly record struct LoginDialogResult(
        ContentDialogResult Result,
        string? Username,
        string Password,
        bool StoreCredential);
}
