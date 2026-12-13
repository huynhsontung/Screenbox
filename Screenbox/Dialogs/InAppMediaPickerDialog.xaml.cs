using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Screenbox.UI.Input;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Screenbox.Dialogs;

public sealed partial class InAppMediaPickerDialog : ContentDialog
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<InAppMediaPickerDialog>? _logger;
    private InAppPickerResult? _confirmedResult;
    private bool _isConfirming;

    internal CommonViewModel Common { get; }

    internal InAppMediaPickerViewModel ViewModel { get; }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    public InAppMediaPickerDialog()
    {
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        ViewModel = Ioc.Default.GetRequiredService<InAppMediaPickerViewModel>();
        _logger = Ioc.Default.GetService<ILogger<InAppMediaPickerDialog>>();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        DefaultStyleKey = typeof(ContentDialog);
        InitializeComponent();
        FlowDirection = GlobalizationHelper.GetFlowDirection();
        RequestedTheme = ((FrameworkElement)Window.Current.Content).RequestedTheme;
        FocusRetentionHelper.Attach(this, UsbTabButton);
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

        var dialog = new InAppMediaPickerDialog();
        await dialog.ViewModel.InitializeAsync(request, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        EventHandler? confirmHandler = null;
        confirmHandler = async (_, _) =>
        {
            try
            {
                await dialog.ConfirmAndHideAsync(overrideFolderEntry: null, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Ignore canceled dialog confirmations.
            }
            catch (Exception ex)
            {
                dialog._logger?.LogWarning(ex, "Unhandled exception while confirming in-app media picker.");
            }
        };
        dialog.ViewModel.ConfirmRequested += confirmHandler;

        using CancellationTokenRegistration cancelRegistration = cancellationToken.Register(() =>
        {
            dialog._dispatcherQueue.TryEnqueue(dialog.Hide);
        });

        try
        {
            ContentDialogResult dialogResult = await dialog.ShowAsync();
            if (dialog._confirmedResult is not null)
            {
                return dialog._confirmedResult;
            }

            return dialogResult == ContentDialogResult.Primary
                ? await dialog.ViewModel.BuildResultAsync(preferCurrentFolder: true, cancellationToken: cancellationToken)
                : null;
        }
        finally
        {
            dialog.ViewModel.ConfirmRequested -= confirmHandler;
        }
    }

    private async Task ConfirmAndHideAsync(InAppPickerEntry? overrideFolderEntry, CancellationToken cancellationToken)
    {
        if (_isConfirming)
        {
            return;
        }

        _isConfirming = true;
        try
        {
            InAppPickerResult? result = await ViewModel.BuildResultAsync(
                overrideFolderEntry,
                cancellationToken: cancellationToken);
            if (result is not null)
            {
                _confirmedResult = result;
                Hide();
            }
        }
        catch (OperationCanceledException)
        {
            // Ignore canceled confirmation requests.
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to confirm in-app media picker selection.");
        }
        finally
        {
            _isConfirming = false;
        }
    }

    private void UsbTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectTabCommand.Execute(InAppPickerSourceTab.UsbDevices);
    }

    private void NetworkTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectTabCommand.Execute(InAppPickerSourceTab.Network);
    }

    private void LibraryTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectTabCommand.Execute(InAppPickerSourceTab.Library);
    }

    private void BreadcrumbBar_OnItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        ViewModel.GoToBreadcrumbCommand.Execute(args.Index);
    }

    private void EntriesListView_OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is InAppPickerEntry entry)
        {
            ViewModel.ActivateEntryCommand.Execute(entry);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    private void EntriesListView_OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: InAppPickerEntry entry })
        {
            ViewModel.FocusedEntry = entry;
        }
    }

    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private void EntriesListView_OnLostFocus(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null)
        {
            ViewModel.FocusedEntry = null;
            return;
        }

        DependencyObject? newlyFocused = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        if (!IsDescendantOf(newlyFocused, EntriesListView))
        {
            ViewModel.FocusedEntry = null;
        }
    }

    private static bool IsDescendantOf(DependencyObject? element, DependencyObject ancestor)
    {
        DependencyObject? current = element;
        while (current is not null)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private async void InAppMediaPickerDialog_OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        try
        {
            InAppPickerResult? result = await ViewModel.BuildResultAsync(preferCurrentFolder: true);
            if (result is null)
            {
                args.Cancel = true;
                return;
            }

            _confirmedResult = result;
        }
        catch (OperationCanceledException)
        {
            args.Cancel = true;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to confirm primary button in in-app media picker.");
            args.Cancel = true;
        }
        finally
        {
            deferral.Complete();
        }
    }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    private async void InAppMediaPickerDialog_OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        try
        {
            if (XboxHelper.IsGamepadPageNavigationDirection(e.OriginalKey))
            {
                FocusNavigationDirection direction = XboxHelper.GetPageNavigationDirection(e.OriginalKey);
                if (direction == FocusNavigationDirection.Left)
                {
                    ViewModel.PreviousTabCommand.Execute(null);
                    e.Handled = true;
                    return;
                }

                if (direction == FocusNavigationDirection.Right)
                {
                    ViewModel.NextTabCommand.Execute(null);
                    e.Handled = true;
                    return;
                }
            }

            if (XboxHelper.IsGamepadNavigationCancel(e.OriginalKey))
            {
                if (ViewModel.CanGoBack)
                {
                    e.Handled = true;
                    await ViewModel.GoBackAsync();
                }

                return;
            }

            if (e.OriginalKey == VirtualKey.GamepadX)
            {
                InAppPickerEntry? focused = (FocusManager.GetFocusedElement(XamlRoot) as FrameworkElement)?.DataContext as InAppPickerEntry
                    ?? ViewModel.FocusedEntry;

                if (ViewModel.IsOpenFolderMode)
                {
                    InAppPickerEntry? folderEntry = focused is { IsBrowsable: true, IsEnabled: true } ? focused : null;
                    if (ViewModel.CanSelectCurrentFolder || folderEntry is not null)
                    {
                        e.Handled = true;
                        await ConfirmAndHideAsync(folderEntry, CancellationToken.None);
                    }

                    return;
                }

                if (ViewModel.IsMultiSelect)
                {
                    e.Handled = true;
                    if (focused is { IsSelectable: true, IsEnabled: true })
                    {
                        ViewModel.ToggleSelectionCommand.Execute(focused);
                    }
                    else
                    {
                        ViewModel.SelectAllCommand.Execute(null);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ignore canceled key-navigation operations.
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Unhandled exception handling preview key down in in-app media picker.");
        }
    }
}
