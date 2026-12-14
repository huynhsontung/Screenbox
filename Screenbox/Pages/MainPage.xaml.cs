using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Screenbox.Dialogs;
using Screenbox.Helpers;
using Screenbox.UI.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Devices.Input;
using Windows.Foundation;
using Windows.Graphics.Display;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

using NavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using NavigationViewBackRequestedEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewBackRequestedEventArgs;
using NavigationViewDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewDisplayMode;
using NavigationViewDisplayModeChangedEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewDisplayModeChangedEventArgs;
using NavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using NavigationViewItemInvokedEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewItemInvokedEventArgs;
using NavigationViewPaneDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode;

namespace Screenbox.Pages;

public sealed partial class MainPage : Page,
    IContentFrame,
    IRecipient<TenFootModeChangedMessage>,
    IRecipient<BackNavigationStateChangedMessage>,
    IRecipient<InAppPickerRequestMessage>,
    IRecipient<InAppSavePlaylistRequestMessage>
{
    public Type ContentSourcePageType => ContentFrame.SourcePageType;

    public object? FrameContent => ContentFrame.Content;

    public bool CanGoBack => ContentFrame.CanGoBack;

    private MainPageViewModel ViewModel => (MainPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    internal GamepadHintsViewModel HintsViewModel { get; }

    private readonly Dictionary<string, Type> _pages;
    private readonly ILogger<MainPage> _logger;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly KeyEventHandler _previewKeyDownHandler;
    private readonly PointerEventHandler _pointerPressedHandler;
    private readonly PointerEventHandler _pointerMovedHandler;
    private readonly SemaphoreSlim _pickerDialogGate = new(1, 1);
    private Point? _lastPointerPosition;
    private Frame? _attachedInnerFrame;

    public MainPage()
    {
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        HintsViewModel = Ioc.Default.GetRequiredService<GamepadHintsViewModel>();
        InitializeComponent();
        UpdateBackdropMaterial(Common.IsTenFootEnabled);
        UpdateTenFootShellSurfaces(Common.IsTenFootEnabled);
        ActualThemeChanged += (_, _) => UpdateTenFootShellSurfaces(Common.IsTenFootEnabled);
        Unloaded += MainPage_Unloaded;
        EnsureMessengerRegistered();

        _pages = new Dictionary<string, Type>
        {
            { "home", typeof(HomePage) },
            { "videos", typeof(VideosPage) },
            { "music", typeof(MusicPage) },
            { "queue", typeof(PlayQueuePage) },
            { "network", typeof(NetworkPage) },
            { "playlists", typeof(PlaylistsPage) },
            { "settings", typeof(SettingsPage) }
        };

        _logger = DefaultLogging.CreateLogger<MainPage>();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        DataContext = Ioc.Default.GetRequiredService<MainPageViewModel>();
        _previewKeyDownHandler = MainPage_PreviewKeyDown;
        _pointerPressedHandler = MainPage_PointerPressed;
        _pointerMovedHandler = MainPage_PointerMoved;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ContentFrame.Navigating += ContentFrame_Navigating;
        UpdateTenFootNavigationMode(Common.IsTenFootEnabled);
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        UpdateBackdropMaterial(message.IsTenFootEnabled);
        UpdateTenFootShellSurfaces(message.IsTenFootEnabled);
        UpdateTenFootNavigationMode(message.IsTenFootEnabled);
    }

    public void Receive(BackNavigationStateChangedMessage message)
    {
        UpdateCanGoBack();
    }

    public void Receive(InAppPickerRequestMessage message)
    {
        message.Reply(_dispatcherQueue.EnqueueAsync(() =>
            ShowPickerDialogAsync(() => InAppMediaPickerDialog.ShowAsync(message.Request, message.CancellationToken))));
    }

    public void Receive(InAppSavePlaylistRequestMessage message)
    {
        message.Reply(_dispatcherQueue.EnqueueAsync(() =>
            ShowPickerDialogAsync(() => InAppSavePlaylistDialog.ShowAsync(message.Request, message.CancellationToken))));
    }

    private void EnsureMessengerRegistered()
    {
        if (!WeakReferenceMessenger.Default.IsRegistered<TenFootModeChangedMessage>(this))
        {
            WeakReferenceMessenger.Default.Register<TenFootModeChangedMessage>(this);
        }

        if (!WeakReferenceMessenger.Default.IsRegistered<BackNavigationStateChangedMessage>(this))
        {
            WeakReferenceMessenger.Default.Register<BackNavigationStateChangedMessage>(this);
        }

        if (!WeakReferenceMessenger.Default.IsRegistered<InAppPickerRequestMessage>(this))
        {
            WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(this);
        }

        if (!WeakReferenceMessenger.Default.IsRegistered<InAppSavePlaylistRequestMessage>(this))
        {
            WeakReferenceMessenger.Default.Register<InAppSavePlaylistRequestMessage>(this);
        }
    }

    private async Task<InAppPickerResult?> ShowPickerDialogAsync(Func<Task<InAppPickerResult?>> showDialogAsync)
    {
        if (!await _pickerDialogGate.WaitAsync(0))
        {
            return null;
        }

        try
        {
            if (HasOpenContentDialog())
            {
                _logger.LogWarning("Skipping in-app picker dialog because another ContentDialog is already open.");
                return null;
            }

            return await showDialogAsync();
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80000019))
        {
            _logger.LogWarning(ex, "Skipped in-app picker dialog because a ContentDialog is already open.");
            return null;
        }
        finally
        {
            _pickerDialogGate.Release();
        }
    }

    [DynamicWindowsRuntimeCast(typeof(ContentDialog))]
    private bool HasOpenContentDialog()
    {
        IReadOnlyList<Windows.UI.Xaml.Controls.Primitives.Popup> openPopups = XamlRoot is not null
            ? VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot)
            : Window.Current is not null
                ? VisualTreeHelper.GetOpenPopups(Window.Current)
                : Array.Empty<Windows.UI.Xaml.Controls.Primitives.Popup>();

        foreach (Windows.UI.Xaml.Controls.Primitives.Popup popup in openPopups)
        {
            if (!popup.IsOpen || popup.Child is null)
            {
                continue;
            }

            if (popup.Child is ContentDialog || popup.Child.FindDescendant<ContentDialog>() is not null)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsNavViewGamepadEnabled(bool playerVisible) => !playerVisible;

    private Thickness GetBrowseHintsMargin(bool isTenFootEnabled) =>
        isTenFootEnabled ? new Thickness(48, 4, 48, 20) : new Thickness(16, 4, 16, 8);

    private void UpdateBackdropMaterial(bool isTenFootEnabled)
    {
        Microsoft.UI.Xaml.Controls.BackdropMaterial.SetApplyToRootOrPageBackground(this, !isTenFootEnabled);
    }

    [DynamicWindowsRuntimeCast(typeof(Brush))]
    private void UpdateTenFootShellSurfaces(bool isTenFootEnabled)
    {
        if (isTenFootEnabled &&
            Application.Current.Resources.TryGetValue("TvShellSurfaceBrush", out object? shellBrushObj) &&
            shellBrushObj is Brush shellBrush)
        {
            NavView.Resources["NavigationViewDefaultPaneBackground"] = shellBrush;
            NavView.Resources["NavigationViewExpandedPaneBackground"] = shellBrush;
            NavView.Resources["NavigationViewTopPaneBackground"] = shellBrush;
            NavView.Resources["TopNavigationViewTopNavGridMargin"] = DeviceInfoHelper.IsXbox
                ? new Thickness(48, 24, 48, 0)
                : new Thickness(48, 4, 48, 0);
            NavView.Resources["TopNavigationViewContentGridBorderThickness"] = new Thickness(0);
        }
        else
        {
            NavView.Resources.Remove("NavigationViewDefaultPaneBackground");
            NavView.Resources.Remove("NavigationViewExpandedPaneBackground");
            NavView.Resources.Remove("NavigationViewTopPaneBackground");
            NavView.Resources.Remove("TopNavigationViewTopNavGridMargin");
            NavView.Resources.Remove("TopNavigationViewContentGridBorderThickness");
        }

        if (NavView.IsLoaded)
        {
            ElementTheme previous = NavView.RequestedTheme;
            NavView.RequestedTheme = NavView.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            NavView.RequestedTheme = previous;
        }
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationViewItem))]
    private void UpdateTenFootNavigationMode(bool isTenFootEnabled)
    {
        Type? activePageType = ContentFrame.CurrentSourcePageType;
        NavigationViewItem? previousItem = NavView.SelectedItem as NavigationViewItem;
        NavigationViewPaneDisplayMode targetMode = isTenFootEnabled
            ? NavigationViewPaneDisplayMode.Top
            : NavigationViewPaneDisplayMode.Auto;

        if (NavView.PaneDisplayMode != targetMode)
        {
            NavView.PaneDisplayMode = targetMode;
        }

        if (activePageType is not null)
        {
            NavigationViewItem? restoredItem = GetNavigationItemForPageType(activePageType);
            if (restoredItem is null &&
                ContentFrame.BackStack.LastOrDefault()?.Parameter is { } backParam &&
                ViewModel.TryGetPageTypeFromParameter(backParam, out Type rootPageType))
            {
                restoredItem = GetNavigationItemForPageType(rootPageType);
            }

            if (restoredItem is not null)
            {
                NavView.SelectedItem = restoredItem;
            }
            else if (previousItem is not null)
            {
                NavView.SelectedItem = previousItem;
            }
        }
        else if (previousItem is not null)
        {
            NavView.SelectedItem = previousItem;
        }

        ViewModel.NavigationViewDisplayMode = (Windows.UI.Xaml.Controls.NavigationViewDisplayMode)NavView.DisplayMode;
        UpdateNavigationViewState(NavView.DisplayMode, NavView.IsPaneOpen);
        UpdateCanGoBack();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        PlayerFrame.Navigate(typeof(PlayerPage), e.Parameter);
        if (e.Parameter is true)
        {
            ViewModel.PlayerVisible = true;
        }

        // NavView remembers if the pane was open last time
        ViewModel.IsPaneOpen = NavView.IsPaneOpen;
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (XboxHelper.IsGamepadNavigationInput(e.Key))
        {
            ViewModel.HandleGamepadKey(e.Key);
        }

        base.OnKeyDown(e);
    }

    public void GoBack()
    {
        TryGoBack();
    }

    public void NavigateContent(Type pageType, object? parameter)
    {
        ViewModel.PlayerVisible = false;
        ContentFrame.Navigate(pageType, parameter, new SuppressNavigationTransitionInfo());
    }

    private void MainPage_Loaded(object sender, RoutedEventArgs e)
    {
        EnsureMessengerRegistered();
        Window.Current.Dispatcher.AcceleratorKeyActivated += CoreDispatcher_AcceleratorKeyActivated;
        SystemNavigationManager.GetForCurrentView().BackRequested += System_BackRequested;
        Window.Current.CoreWindow.PointerPressed += CoreWindow_PointerPressed;
        Window.Current.SizeChanged += Window_SizeChanged;
        AddHandler(PreviewKeyDownEvent, _previewKeyDownHandler, true);
        AddHandler(PointerPressedEvent, _pointerPressedHandler, true);
        AddHandler(PointerMovedEvent, _pointerMovedHandler, true);

        var bounds = Window.Current.Bounds;
        LayoutDiagnostics.UpdateWindowSize(bounds.Width, bounds.Height);
        LayoutDiagnostics.UpdatePlayerVisible(ViewModel.PlayerVisible);
        LayoutDiagnostics.UpdateNavDisplayMode(NavView.DisplayMode.ToString());

        try
        {
            DisplayInformation displayInformation = DisplayInformation.GetForCurrentView();
            LayoutDiagnostics.UpdateDisplayInfo(displayInformation);
            displayInformation.DpiChanged += DisplayInformation_DpiChanged;
        }
        catch
        {
            // DisplayInformation may be unavailable in non-standard views
        }

        UpdateTenFootNavigationMode(Common.IsTenFootEnabled);
        if (ContentFrame.Content is not null && _attachedInnerFrame is null)
        {
            AttachInnerFrame(ContentFrame.Content);
            UpdateCanGoBack();
        }

        if (!ViewModel.PlayerVisible)
        {
            AppTitleBar.RefreshDragRegion();
            if (ContentFrame.Content == null)
            {
                NavView_Navigate("home");
                _ = ViewModel.FetchLibraries();
            }
        }
    }

    private static void Window_SizeChanged(object sender, WindowSizeChangedEventArgs e)
    {
        LayoutDiagnostics.UpdateWindowSize(e.Size.Width, e.Size.Height);
    }

    private static void DisplayInformation_DpiChanged(DisplayInformation sender, object args)
    {
        LayoutDiagnostics.UpdateDisplayInfo(sender);
    }

    private void MainPage_Unloaded(object sender, RoutedEventArgs e)
    {
        WeakReferenceMessenger.Default.UnregisterAll(this);
        DetachInnerFrame();
        RemoveHandler(PreviewKeyDownEvent, _previewKeyDownHandler);
        RemoveHandler(PointerPressedEvent, _pointerPressedHandler);
        RemoveHandler(PointerMovedEvent, _pointerMovedHandler);
    }

    private void MainPage_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (XboxHelper.IsGamepadNavigationInput(e.OriginalKey))
        {
            HintsViewModel.NotifyGamepadInput();
        }

        UpdateCanGoBack();
    }

    private void MainPage_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType is PointerDeviceType.Mouse or PointerDeviceType.Touch or PointerDeviceType.Pen)
        {
            _lastPointerPosition = e.GetCurrentPoint(this).Position;
            HintsViewModel.NotifyPointerInput();
        }

        UpdateCanGoBack();
    }

    private void MainPage_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType is not (PointerDeviceType.Mouse or PointerDeviceType.Touch or PointerDeviceType.Pen))
        {
            return;
        }

        Point position = e.GetCurrentPoint(this).Position;
        if (_lastPointerPosition is not { } previous)
        {
            _lastPointerPosition = position;
            return;
        }

        double dx = position.X - previous.X;
        double dy = position.Y - previous.Y;
        if ((dx * dx) + (dy * dy) < 144.0)
        {
            return;
        }

        _lastPointerPosition = position;
        HintsViewModel.NotifyPointerInput();
    }

    private void UpdateCanGoBack()
    {
        HintsViewModel.CanGoBack = ContentFrame.CanGoBack || ContentFrame.Content is IContentFrame { CanGoBack: true };
    }

    [DynamicWindowsRuntimeCast(typeof(Frame))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private void AttachInnerFrame(object? content)
    {
        DetachInnerFrame();
        if (content is not IContentFrame)
        {
            return;
        }

        Frame? innerFrame = content is IInnerFrameHost host
            ? host.InnerFrame
            : content is DependencyObject root
                ? root.FindDescendant<Frame>()
                : null;

        if (innerFrame is not null)
        {
            _attachedInnerFrame = innerFrame;
            _attachedInnerFrame.Navigated += InnerContentFrame_Navigated;
        }
    }

    private void DetachInnerFrame()
    {
        if (_attachedInnerFrame is not null)
        {
            _attachedInnerFrame.Navigated -= InnerContentFrame_Navigated;
            _attachedInnerFrame = null;
        }
    }

    private void InnerContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        UpdateCanGoBack();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.PlayerVisible))
        {
            LayoutDiagnostics.UpdatePlayerVisible(ViewModel.PlayerVisible);
            UpdateNavigationViewState(NavView.DisplayMode, NavView.IsPaneOpen);

            if (!ViewModel.PlayerVisible)
            {
                AppTitleBar.RefreshDragRegion();
                if (ContentFrame.Content is null)
                {
                    _ = ViewModel.FetchLibraries();
                    // Defer initial Home navigation until after the current PlayerVisible
                    // transition settles so AnimateSelectionChanged doesn't run while
                    // NavigationView is still leaving the Hidden visual state.
                    _dispatcherQueue.TryEnqueue(() =>
                    {
                        if (!ViewModel.PlayerVisible && ContentFrame.Content is null)
                        {
                            NavView_Navigate("home");
                        }
                    });
                }
            }

            AppTitleBar.RefreshCaptionButtonColors(); // We invoke it as late as possible to ensure the title bar is visible.
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Frame))]
    private void ContentFrame_Navigating(object sender, NavigatingCancelEventArgs e)
    {
        string toPage = e.SourcePageType?.Name ?? string.Empty;
        LayoutDiagnostics.UpdateCurrentPage(toPage);
        _logger.LogInformation("Navigation requested from {FromPage} to {ToPage} with mode {NavigationMode}.",
            ((Frame)sender).CurrentSourcePageType?.Name ?? string.Empty,
            toPage,
            e.NavigationMode);
    }

    private void ContentFrame_NavigationFailed(object sender, NavigationFailedEventArgs e)
    {
        throw new Exception("Failed to load Page " + e.SourcePageType.FullName, e.Exception);
    }

    private void NavView_OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is { Tag: string navItemTag })
        {
            NavView_Navigate(navItemTag);
        }
    }

    private void NavView_Navigate(string navItemTag)
    {
        Type? pageType = _pages.GetValueOrDefault(navItemTag);
        // Get the page type before navigation so you can prevent duplicate
        // entries in the backstack.
        Type? preNavPageType = ContentFrame.CurrentSourcePageType;

        // Only navigate if the selected page isn't currently loaded.
        if (pageType is not null && !Type.Equals(preNavPageType, pageType))
        {
            ContentFrame.Navigate(pageType, null, new SuppressNavigationTransitionInfo());
        }
    }

    private void CoreDispatcher_AcceleratorKeyActivated(CoreDispatcher sender, AcceleratorKeyEventArgs args)
    {
        if (args is
            {
                EventType: CoreAcceleratorKeyEventType.SystemKeyDown,
                VirtualKey: VirtualKey.Left,
                KeyStatus.IsMenuKeyDown: true,
                Handled: false
            })
        {
            args.Handled = TryGoBack();
        }
    }

    private void System_BackRequested(object? sender, BackRequestedEventArgs e)
    {
        if (!e.Handled)
        {
            e.Handled = TryGoBack();
        }
    }

    private void NavView_BackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
    {
        TryGoBack();
    }

    private void CoreWindow_PointerPressed(CoreWindow sender, PointerEventArgs e)
    {
        // Handle mouse back button.
        if (e.CurrentPoint.Properties.IsXButton1Pressed)
        {
            e.Handled = TryGoBack();
        }
    }

    private bool TryGoBack()
    {
        // Don't go back if the nav pane is overlayed.
        if (NavView.IsPaneOpen &&
            NavView.DisplayMode is NavigationViewDisplayMode.Compact or NavigationViewDisplayMode.Minimal)
            NavView.IsPaneOpen = false;

        if (ViewModel.PlayerVisible && PlayerFrame.Content is PlayerPage { ViewModel: { } vm })
        {
            vm.GoBack();
            return true;
        }

        if (ContentFrame.Content is IContentFrame { CanGoBack: true } page)
        {
            page.GoBack();
            UpdateCanGoBack();
            return true;
        }

        if (!ContentFrame.CanGoBack)
        {
            UpdateCanGoBack();
            return false;
        }

        ContentFrame.GoBack();
        UpdateCanGoBack();
        return true;
    }

    private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        NavView.IsBackEnabled = ContentFrame.CanGoBack;
        AttachInnerFrame(ContentFrame.Content);
        UpdateCanGoBack();

        if (ContentFrame.SourcePageType != null)
        {
            NavigationViewItem? selectedItem = GetNavigationItemForPageType(e.SourcePageType);

            if (selectedItem == null && ViewModel.TryGetPageTypeFromParameter(e.Parameter, out Type pageType))
            {
                selectedItem = GetNavigationItemForPageType(pageType);
            }

            NavView.SelectedItem = selectedItem;
        }
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationViewItem))]
    private NavigationViewItem? GetNavigationItemForPageType(Type pageType)
    {
        KeyValuePair<string, Type> item = _pages.FirstOrDefault(p => p.Value == pageType);
        if (item.Key is null) return null;

        // Settings lives in FooterMenuItems, so search both lists to find its selectable item.
        return NavView.MenuItems
            .Concat(NavView.FooterMenuItems)
            .OfType<NavigationViewItem>()
            .FirstOrDefault(n => n.Tag is string tag && tag == item.Key);
    }

    private void NavView_OnDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
    {
        LayoutDiagnostics.UpdateNavDisplayMode(args.DisplayMode.ToString());
        UpdateNavigationViewState(args.DisplayMode, NavView.IsPaneOpen);
        ViewModel.NavigationViewDisplayMode = (Windows.UI.Xaml.Controls.NavigationViewDisplayMode)args.DisplayMode;
    }

    private void UpdateNavigationViewState(NavigationViewDisplayMode displayMode, bool paneOpen)
    {
        if (ViewModel.PlayerVisible)
        {
            VisualStateManager.GoToState(this, "Hidden", true);
            return;
        }

        if (Common.IsTenFootEnabled)
        {
            VisualStateManager.GoToState(this, DeviceInfoHelper.IsXbox ? "TopTenFootXbox" : "TopTenFoot", true);
            return;
        }

        switch (displayMode)
        {
            case NavigationViewDisplayMode.Minimal:
                VisualStateManager.GoToState(this, "Minimal", true);
                break;
            case NavigationViewDisplayMode.Compact when paneOpen:
                VisualStateManager.GoToState(this, "CompactPaneOverlay", true);
                break;
            case NavigationViewDisplayMode.Expanded when paneOpen:
                VisualStateManager.GoToState(this, "Expanded", true);
                break;
            case NavigationViewDisplayMode.Expanded:
            case NavigationViewDisplayMode.Compact:
                VisualStateManager.GoToState(this, "Compact", true);
                break;
        }
    }

    private void NavView_OnPaneOpening(NavigationView sender, object args)
    {
        UpdateNavigationViewState(sender.DisplayMode, sender.IsPaneOpen);
    }

    private void NavView_OnPaneClosing(NavigationView sender, object args)
    {
        // Deferred to ensure IsPaneOpen reports the correct state
        // when closing the pane via gamepad.
        _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal,
            () => UpdateNavigationViewState(sender.DisplayMode, sender.IsPaneOpen));
    }

    private void NavViewSearchBox_OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ViewModel.UpdateSearchSuggestions(sender.Text);
        }
    }

    private void NavViewSearchBox_OnSuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        // Update the text box when navigating through the suggestion list using the keyboard.
        if (args.SelectedItem is SearchSuggestion suggestion)
        {
            // We set sender.Text directly instead of ViewModel.SearchQuery
            // to avoid triggering TextChanged event.
            sender.Text = suggestion.Text;
        }
    }

    private void NavViewSearchBox_OnQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is SearchSuggestion suggestion)
        {
            ViewModel.SelectSuggestion(suggestion);
        }
        else
        {
            ViewModel.SubmitSearch(args.QueryText);
        }

        ViewModel.SearchQuery = string.Empty;
        ViewModel.ClearSearchSuggestions();
        if (NavView.IsPaneOpen && NavView.DisplayMode != NavigationViewDisplayMode.Expanded)
        {
            ViewModel.IsPaneOpen = false;
        }
    }

    /// <summary>
    /// Give the <see cref="NavViewSearchBox"/> text entry box focus ("Focused" visual state) through the keyboard shortcut combination.
    /// </summary>
    private void NavViewSearchBoxKeyboardAcceleratorFocus_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        NavViewSearchBox.Focus(FocusState.Keyboard);
        args.Handled = true;
    }

    /// <summary>
    /// Give the <see cref="NavViewSearchBox"/> text entry box focus ("Focused" visual state) through the access key combination.
    /// </summary
    private void NavViewSearchBox_OnAccessKeyInvoked(UIElement sender, AccessKeyInvokedEventArgs args)
    {
        NavViewSearchBox.Focus(FocusState.Keyboard);
        args.Handled = true;
    }

    private void NavView_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.AcceptedOperation = DataPackageOperation.Link;
        if (e.DragUIOverride != null) e.DragUIOverride.Caption = Strings.Resources.Play;
    }

    private void NavView_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ViewModel.OnDrop(e.DataView);
    }
}
