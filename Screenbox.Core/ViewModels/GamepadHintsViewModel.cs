using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// Manages contextual gamepad button hint state across browse pages, dialogs, and player OSD surfaces.
/// </summary>
public sealed partial class GamepadHintsViewModel : ObservableRecipient,
    IRecipient<TenFootModeChangedMessage>,
    IRecipient<PropertyChangedMessage<PlayerVisibilityState>>,
    IRecipient<PlayerControlsVisibilityChangedMessage>,
    IRecipient<ModalDialogVisibilityChangedMessage>,
    IRecipient<PlayerQuickOptionsVisibilityChangedMessage>
{
    private readonly GeneralSettingsContext _generalSettings;
    private readonly PlayQueueContext _playQueueContext;
    private readonly GamepadInputHysteresis _hysteresis = new();

    [ObservableProperty] public partial bool IsTenFootEnabled { get; set; }
    [ObservableProperty] public partial bool IsGamepadInputActive { get; set; }
    [ObservableProperty] public partial bool HasActivePlayback { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; set; }
    [ObservableProperty] public partial bool CanGoBack { get; set; }
    [ObservableProperty] public partial bool IsPlayerVisible { get; set; }
    [ObservableProperty] public partial bool IsPlayerControlsVisible { get; set; } = true;
    [ObservableProperty] public partial bool IsQuickOptionsOpen { get; set; }
    [ObservableProperty] public partial int ModalDialogDepth { get; set; }
    [ObservableProperty] public partial GamepadHintMode ActiveMode { get; set; }
    [ObservableProperty] public partial bool ShouldShowHints { get; set; }
    [ObservableProperty] public partial bool ShouldShowBrowseHints { get; set; }
    [ObservableProperty] public partial bool ShouldShowPlayerOsdHints { get; set; }

    /// <summary>
    /// Gets a value indicating whether at least one modal dialog is currently open.
    /// </summary>
    public bool IsModalDialogOpen => ModalDialogDepth > 0;

    /// <summary>
    /// Gets the ordered collection of active contextual gamepad button hints.
    /// </summary>
    public ObservableCollection<GamepadHintItem> Hints { get; } = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="GamepadHintsViewModel"/> class.
    /// </summary>
    /// <param name="generalSettings">The general application settings context.</param>
    /// <param name="playQueueContext">The global play queue context.</param>
    public GamepadHintsViewModel(
        GeneralSettingsContext generalSettings,
        PlayQueueContext playQueueContext)
    {
        _generalSettings = generalSettings;
        _playQueueContext = playQueueContext;

        IsTenFootEnabled = _generalSettings.UseTenFootUi;
        _playQueueContext.PropertyChanged += PlayQueueContext_OnPropertyChanged;
        _playQueueContext.Items.CollectionChanged += PlayQueueItems_OnCollectionChanged;

        Messenger.Register<TenFootModeChangedMessage>(this);
        Messenger.Register<PropertyChangedMessage<PlayerVisibilityState>>(this);
        Messenger.Register<PlayerControlsVisibilityChangedMessage>(this);
        Messenger.Register<ModalDialogVisibilityChangedMessage>(this);
        Messenger.Register<PlayerQuickOptionsVisibilityChangedMessage>(this);

        RefreshState();
    }

    /// <inheritdoc />
    public void Receive(TenFootModeChangedMessage message)
    {
        IsTenFootEnabled = message.IsTenFootEnabled;
        RefreshState();
    }

    /// <inheritdoc />
    public void Receive(PropertyChangedMessage<PlayerVisibilityState> message)
    {
        IsPlayerVisible = message.NewValue == PlayerVisibilityState.Visible;
        if (!IsPlayerVisible)
        {
            IsQuickOptionsOpen = false;
            IsPlayerControlsVisible = true;
        }

        RefreshState();
    }

    /// <inheritdoc />
    public void Receive(PlayerControlsVisibilityChangedMessage message)
    {
        IsPlayerControlsVisible = message.Value;
        RefreshState();
    }

    /// <inheritdoc />
    public void Receive(ModalDialogVisibilityChangedMessage message)
    {
        ModalDialogDepth = message.IsOpen
            ? ModalDialogDepth + 1
            : Math.Max(0, ModalDialogDepth - 1);
        OnPropertyChanged(nameof(IsModalDialogOpen));
        RefreshState();
    }

    /// <inheritdoc />
    public void Receive(PlayerQuickOptionsVisibilityChangedMessage message)
    {
        IsQuickOptionsOpen = message.IsOpen;
        RefreshState();
    }

    /// <summary>
    /// Records gamepad input, immediately activating gamepad hint display if needed.
    /// </summary>
    /// <param name="timestampMs">Optional monotonic timestamp in milliseconds.</param>
    public void NotifyGamepadInput(long? timestampMs = null)
    {
        long ts = timestampMs ?? Environment.TickCount64;
        if (_hysteresis.OnGamepadInput(ts))
        {
            IsGamepadInputActive = _hysteresis.IsGamepadInputActive;
            RefreshState();
        }
    }

    /// <summary>
    /// Records pointer input, deactivating desktop gamepad hints only after cooldown hysteresis.
    /// </summary>
    /// <param name="timestampMs">Optional monotonic timestamp in milliseconds.</param>
    public void NotifyPointerInput(long? timestampMs = null)
    {
        long ts = timestampMs ?? Environment.TickCount64;
        if (_hysteresis.OnPointerInput(ts))
        {
            IsGamepadInputActive = _hysteresis.IsGamepadInputActive;
            RefreshState();
        }
    }

    partial void OnCanGoBackChanged(bool value)
    {
        RefreshState();
    }

    private void PlayQueueContext_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayQueueContext.CurrentItem) or nameof(PlayQueueContext.IsPlaying))
        {
            RefreshState();
        }
    }

    private void PlayQueueItems_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshState();
    }

    private void RefreshState()
    {
        HasActivePlayback = _playQueueContext.CurrentItem is not null || _playQueueContext.Items.Count > 0;
        IsPlaying = _playQueueContext.IsPlaying;
        IsGamepadInputActive = _hysteresis.IsGamepadInputActive;
        ShouldShowHints = _hysteresis.ShouldShowHints(IsTenFootEnabled);

        ActiveMode = IsModalDialogOpen
            ? GamepadHintMode.Dialog
            : IsPlayerVisible && IsQuickOptionsOpen
                ? GamepadHintMode.QuickOptions
                : IsPlayerVisible
                    ? GamepadHintMode.PlayerOsd
                    : GamepadHintMode.Browse;

        ShouldShowBrowseHints = ShouldShowHints && !IsPlayerVisible;
        ShouldShowPlayerOsdHints = ShouldShowHints && IsPlayerVisible &&
                                   (IsPlayerControlsVisible || IsQuickOptionsOpen || IsModalDialogOpen);

        IReadOnlyList<GamepadHintItem> evaluated = GamepadHintsEvaluator.Evaluate(
            ActiveMode,
            HasActivePlayback,
            CanGoBack,
            IsModalDialogOpen,
            IsPlaying);

        SyncHints(evaluated);
    }

    private void SyncHints(IReadOnlyList<GamepadHintItem> target)
    {
        for (int i = 0; i < target.Count; i++)
        {
            GamepadHintItem item = target[i];
            if (i < Hints.Count)
            {
                if (!Equals(Hints[i], item))
                {
                    Hints[i] = item;
                }
            }
            else
            {
                Hints.Add(item);
            }
        }

        for (int i = Hints.Count - 1; i >= target.Count; i--)
        {
            Hints.RemoveAt(i);
        }
    }
}
