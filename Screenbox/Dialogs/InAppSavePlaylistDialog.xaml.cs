using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Screenbox.UI.Input;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace Screenbox.Dialogs;

public sealed partial class InAppSavePlaylistDialog : ContentDialog
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<InAppSavePlaylistDialog>? _logger;
    private InAppPickerResult? _result;
    private CancellationToken _cancellationToken;

    internal CommonViewModel Common { get; }

    internal InAppSavePlaylistViewModel ViewModel { get; }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    public InAppSavePlaylistDialog()
    {
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        ViewModel = Ioc.Default.GetRequiredService<InAppSavePlaylistViewModel>();
        _logger = Ioc.Default.GetService<ILogger<InAppSavePlaylistDialog>>();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        DefaultStyleKey = typeof(ContentDialog);
        InitializeComponent();
        FlowDirection = GlobalizationHelper.GetFlowDirection();
        RequestedTheme = ((FrameworkElement)Window.Current.Content).RequestedTheme;
        FocusRetentionHelper.Attach(this, FileNameTextBox);
    }

    public static async Task<InAppPickerResult?> ShowAsync(
        InAppPickerRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var dialog = new InAppSavePlaylistDialog
        {
            _cancellationToken = cancellationToken
        };

        await dialog.ViewModel.InitializeAsync(request, cancellationToken);
        await dialog.ViewModel.CheckCollisionAsync(cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        using CancellationTokenRegistration cancelRegistration = cancellationToken.Register(() =>
        {
            dialog._dispatcherQueue.TryEnqueue(dialog.Hide);
        });

        ContentDialogResult dialogResult = await dialog.ShowAsync();
        return dialogResult == ContentDialogResult.Primary ? dialog._result : null;
    }

    private void BreadcrumbBar_OnItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        ViewModel.GoToBreadcrumbCommand.Execute(args.Index);
    }

    private void FoldersListView_OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is InAppPickerEntry entry)
        {
            ViewModel.OpenFolderCommand.Execute(entry);
        }
    }

    private async void FileNameTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            await ViewModel.CheckCollisionAsync(_cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Ignore canceled collision probes.
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Unhandled exception checking playlist filename collision.");
        }
    }

    private async void InAppSavePlaylistDialog_OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        try
        {
            InAppPickerResult? result = await ViewModel.TryCreateSaveResultAsync(_cancellationToken);
            if (result is null)
            {
                args.Cancel = true;
                return;
            }

            _result = result;
        }
        catch (OperationCanceledException)
        {
            args.Cancel = true;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to create playlist export result.");
            args.Cancel = true;
        }
        finally
        {
            deferral.Complete();
        }
    }

    private async void InAppSavePlaylistDialog_OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        try
        {
            if (XboxHelper.IsGamepadNavigationCancel(e.OriginalKey) && ViewModel.CanNavigateUp)
            {
                e.Handled = true;
                await ViewModel.GoBackAsync();
            }
        }
        catch (OperationCanceledException)
        {
            // Ignore canceled navigation.
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Unhandled exception handling preview key down in save playlist dialog.");
        }
    }
}
