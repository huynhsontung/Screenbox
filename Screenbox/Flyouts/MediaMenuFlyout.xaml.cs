using System.Collections.Generic;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Screenbox.Behaviors;
using Screenbox.Commands;
using Screenbox.Converters;
using Screenbox.Core;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;

namespace Screenbox.Flyouts;

/// <summary>
/// Provides a context menu for media items with shared playback and management actions.
/// </summary>
/// <remarks>
/// The flyout binds to a single <see cref="ContextItem"/> and resolves either a <see cref="MediaViewModel"/>
/// directly or the wrapped media from a <see cref="StorageItemViewModel"/>.
/// <para>Additional actions can be injected through <see cref="AdditionalItems"/>
/// and are inserted after the properties action when the menu opens.</para>
/// </remarks>
public sealed partial class MediaMenuFlyout : MenuFlyout
{
    private static readonly bool _isApiContract14Present
        = Windows.Foundation.Metadata.ApiInformation.IsApiContractPresent("Windows.Foundation.UniversalApiContract", 14);

    /// <summary>
    /// Gets or sets the media item associated with the current flyout.
    /// </summary>
    /// <value>The media item or storage item that the flyout should act on.</value>
    public object? ContextItem { get; set; }

    /// <summary>
    /// Gets or sets the command to invoke when the play item is tapped.
    /// </summary>
    /// <value>The command to invoke when the play item is tapped.</value>
    public ICommand? PlayCommand { get; set; }

    /// <summary>
    /// Gets or sets the command to invoke when the play next item is tapped.
    /// </summary>
    /// <value>The command to invoke when the play next item is tapped.</value>
    public ICommand? PlayNextCommand { get; set; }

    /// <summary>
    /// Gets or sets the command to invoke when the add to queue item is tapped.
    /// </summary>
    /// <value>The command to invoke when the add to queue item is tapped.</value>
    public ICommand? AddToQueueCommand { get; set; }

    /// <summary>
    /// Gets or sets a value that indicates whether the add to queue item is shown.
    /// </summary>
    /// <value><see langword="true"/> to show the add to queue item; <see langword="false"/>
    /// to hide it. The default is <b>true</b>.</value>
    public bool IsAddToQueueButtonVisible { get; set; } = true;

    /// <summary>
    /// Gets or sets a value that indicates whether the add to playlist item is shown.
    /// </summary>
    /// <value><see langword="true"/> to show the add to playlist item. <see langword="false"/>
    /// to hide the add to playlist item. The default is <b>true</b>.</value>
    public bool IsAddToPlaylistButtonVisible { get; set; } = true;

    /// <summary>
    /// Gets or sets the command to invoke when the remove item is tapped.
    /// </summary>
    /// <value>The command to invoke when the remove item is tapped.</value>
    public ICommand? RemoveCommand { get; set; }

    /// <summary>
    /// Gets or sets the command to invoke when the select item is tapped.
    /// </summary>
    /// <value>The command to invoke when the select item is tapped.</value>
    public ICommand? SelectCommand { get; set; }

    /// <summary>
    /// Gets or sets a value that indicates whether advanced playback options are enabled.
    /// </summary>
    /// <value><see langword="true"/> if advanced playback options should be displayed; otherwise, <see langword="false"/>.</value>
    public bool IsAdvancedModeEnabled { get; set; }

    /// <summary>
    /// Gets the collection used to generate the additional content of the menu.
    /// </summary>
    /// <value>
    /// The collection that is used to generate the additional content of the menu.
    /// The default is an empty collection.
    /// </value>
    /// <remarks>
    /// When the menu opens, each item is placed in order, directly following the
    /// properties item.
    /// </remarks>
    public IList<MenuFlyoutItemBase> AdditionalItems { get; }

    private readonly SetPlaybackOptionsCommand _setPlaybackOptionsCommand = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaMenuFlyout"/> class.
    /// </summary>
    public MediaMenuFlyout()
    {
        this.InitializeComponent();

        AdditionalItems = new List<MenuFlyoutItemBase>();
    }

    private void OnOpening(object sender, object e)
    {
        UpdateAdditionalItems();

        // Resolve the underlying MediaViewModel regardless of whether ContextItem is a
        // MediaViewModel directly, an IMediaContainer, or a StorageItemViewModel wrapping one.
        var mediaVm = ContextItem switch
        {
            MediaViewModel media => media,
            IMediaContainer container => container.Media,
            StorageItemViewModel storageItem => storageItem.Media,
            _ => null,
        };

        bool isPlaying = ContextItem switch
        {
            IRecentItem recentItem => recentItem.IsPlaying,
            IMediaPlaybackState state => state.IsPlaying,
            IMediaContainer container => container.Media.IsPlaying,
            StorageItemViewModel storageItem => storageItem.Media?.IsPlaying ?? false,
            _ => false,
        };

        // MenuFlyout Behavior 
        AddToPlaylistFlyoutBehavior.TargetSubItem = AddToPlaylistSubItem;

        // Play MenuFlyoutItem
        PlayItem.Text = ItemLabelHelper.GetPlayPauseLabel(isPlaying);
        BindCommand(PlayItem, PlayCommand ?? PlayItem.Command, ContextItem);
        PlayItemIcon.Glyph = GlyphConverter.ToPlayPauseGlyph(isPlaying);

        // PlayNext MenuFlyoutItem
        PlayNextItem.Text = Strings.Resources.PlayNext;
        BindCommand(PlayNextItem, PlayNextCommand ?? PlayNextItem.Command, ContextItem);

        // AddToQueue MenuFlyoutItem
        if (IsAddToQueueButtonVisible)
        {
            AddToQueueItem.Text = Strings.Resources.AddToQueue;
            BindCommand(AddToQueueItem, AddToQueueCommand ?? AddToQueueItem.Command, ContextItem);
            AddToQueueItem.Visibility = Visibility.Visible;
            AddToQueueItemIcon.Glyph = GetGlyphForTextDirection("\U000F00C2", "\U000F00C3");
        }
        else
        {
            AddToQueueItem.Visibility = Visibility.Collapsed;
        }

        // AddToPlaylist MenuFlyoutSubItem
        bool canAddToPlaylist = IsAddToPlaylistButtonVisible && ContextItem switch
        {
            AlbumViewModel { HasSongs: false } => false,
            ArtistViewModel { HasSongs: false } => false,
            PlaylistViewModel { HasItems: false } => false,
            _ => true
        };

        if (canAddToPlaylist)
        {
            AddToPlaylistSubItem.Text = Strings.Resources.AddToPlaylist;
            AddToPlaylistSubItem.Visibility = Visibility.Visible;
            AddToPlaylistSubItemIcon.Glyph = !_isApiContract14Present
                ? GetGlyphForTextDirection("\U000F00AA", "\U000F00AB")
                : "\U000F00AA";
        }
        else
        {
            AddToPlaylistSubItem.Visibility = Visibility.Collapsed;
        }

        // Remove MenuFlyoutItem
        RemoveItem.Text = Strings.Resources.Remove;

        if (RemoveCommand is not null)
        {
            BindCommand(RemoveItem, RemoveCommand, ContextItem);
            RemoveItem.Visibility = Visibility.Visible;
        }

        if (mediaVm is not null)
        {
            // OpenWith MenuFlyoutItem
            OpenWithItem.Text = Strings.Resources.OpenWith;
            BindCommand(OpenWithItem, OpenWithItem.Command, mediaVm);
            OpenWithItem.Visibility = Visibility.Visible;

            // OpenInFileExplorer MenuFlyoutItem
            if (!DeviceInfoHelper.IsXbox)
            {
                OpenInFileExplorerItem.Text = Strings.Resources.OpenInFileExplorer;
                BindCommand(OpenInFileExplorerItem, OpenInFileExplorerItem.Command, mediaVm);
                OpenInFileExplorerItem.Visibility = Visibility.Visible;
                OpenInFileExplorerItemKeyboardAccelerator.IsEnabled = true;
            }

            // ShowProperties MenuFlyoutItem
            PropertiesItem.Text = Strings.Resources.Properties;
            BindCommand(PropertiesItem, PropertiesItem.Command, mediaVm);
            PropertiesItem.Visibility = Visibility.Visible;
        }
        else
        {
            OpenWithItem.Visibility = Visibility.Collapsed;
            OpenInFileExplorerItem.Visibility = Visibility.Collapsed;
            OpenInFileExplorerItemKeyboardAccelerator.IsEnabled = false;
            PropertiesItem.Visibility = Visibility.Collapsed;
        }

        // Select MenuFlyoutItem
        if (SelectCommand is not null)
        {
            SelectionSeparator.Visibility = Visibility.Visible;

            SelectionItem.Text = Strings.Resources.Select;
            BindCommand(SelectionItem, SelectCommand, ContextItem);
            SelectionItem.Visibility = Visibility.Visible;
            SelectionItemIcon.Glyph = GetGlyphForTextDirection("\uEA20", "\uEA66");
        }

        // Advanced PlaybackOptions MenuFlyoutItem
        if (IsAdvancedModeEnabled && mediaVm is not null)
        {
            AdvancedModeSeparator.Visibility = Visibility.Visible;

            _setPlaybackOptionsCommand.PlayCommand = PlayCommand ?? PlayItem.Command;
            SetPlaybackOptionsItem.Text = Strings.Resources.SetPlaybackOptions;
            BindCommand(SetPlaybackOptionsItem, _setPlaybackOptionsCommand, ContextItem);
            SetPlaybackOptionsItem.Visibility = Visibility.Visible;
        }
        else
        {
            AdvancedModeSeparator.Visibility = Visibility.Collapsed;
            SetPlaybackOptionsItem.Visibility = Visibility.Collapsed;
        }
    }

    private void OnClosing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
    {
        if (args.Cancel)
            return;

        if (!DeviceInfoHelper.IsXbox)
        {
            OpenInFileExplorerItemKeyboardAccelerator.IsEnabled = false;
        }
    }

    private void UpdateAdditionalItems()
    {
        int propertiesIndex = Items.IndexOf(PropertiesItem);
        int insertIndex = propertiesIndex < 0 ? Items.Count : propertiesIndex + 1;

        foreach (var item in AdditionalItems)
        {
            if (Items.Contains(item))
            {
                continue;
            }

            Items.Insert(insertIndex, item);
            insertIndex++;
        }
    }

    /// <summary>
    /// Assigns a command parameter before its command and refreshes CanExecute state so
    /// shared commands re-evaluate against the current target item on flyout open.
    /// </summary>
    private static void BindCommand(MenuFlyoutItem item, ICommand? command, object? parameter)
    {
        item.CommandParameter = parameter;
        item.Command = command;
        if (command is IRelayCommand relayCommand)
        {
            relayCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>
    /// Returns the glyph that matches the current text direction.
    /// </summary>
    /// <param name="leftToRightGlyph">The glyph to use in left-to-right layouts.</param>
    /// <param name="rightToLeftGlyph">The glyph to use in right-to-left layouts.</param>
    /// <returns>The glyph appropriate for the current UI language direction.</returns>
    private static string GetGlyphForTextDirection(string leftToRightGlyph, string rightToLeftGlyph)
    {
        return GlobalizationHelper.IsRightToLeftLanguage ? rightToLeftGlyph : leftToRightGlyph;
    }
}
