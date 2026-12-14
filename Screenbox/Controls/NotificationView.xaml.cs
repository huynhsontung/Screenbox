using System;
using System.Collections.Generic;
using System.Windows.Input;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class NotificationView : UserControl, IRecipient<TenFootModeChangedMessage>
{
    private NotificationViewModel ViewModel => (NotificationViewModel)DataContext;

    internal CommonViewModel Common { get; }

    public NotificationView()
    {
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<NotificationViewModel>();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += (_, _) => UpdateInfoBarSurface();
        UpdateInfoBarSurface();
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        UpdateInfoBarSurface();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!WeakReferenceMessenger.Default.IsRegistered<TenFootModeChangedMessage>(this))
        {
            WeakReferenceMessenger.Default.Register(this);
        }

        UpdateInfoBarSurface();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        WeakReferenceMessenger.Default.UnregisterAll(this);
    }

    [DynamicWindowsRuntimeCast(typeof(ResourceDictionary))]
    [DynamicWindowsRuntimeCast(typeof(AcrylicBrush))]
    private void UpdateInfoBarSurface()
    {
        bool isTenFoot = Common.IsTenFootEnabled;
        foreach (KeyValuePair<object, object> entry in Resources.ThemeDictionaries)
        {
            if (entry.Value is not ResourceDictionary dict ||
                !dict.TryGetValue("InfoBarInformationalSeverityBackgroundBrush", out object? brushObj) ||
                brushObj is not AcrylicBrush acrylicBrush)
            {
                continue;
            }

            bool isLight = string.Equals(entry.Key as string, "Light", StringComparison.Ordinal);
            acrylicBrush.AlwaysUseFallback = isTenFoot;
            acrylicBrush.FallbackColor = isTenFoot
                ? isLight
                    ? Color.FromArgb(0xFF, 0xF0, 0xF0, 0xF4)
                    : Color.FromArgb(0xFF, 0x24, 0x24, 0x28)
                : isLight
                    ? Color.FromArgb(0xFF, 0xF9, 0xF9, 0xF9)
                    : Color.FromArgb(0xFF, 0x2C, 0x2C, 0x2C);
        }
    }

    private ButtonBase? CreateActionButton(NotificationKind kind, string? actionContent, ICommand? actionCommand)
    {
        return kind switch
        {
            NotificationKind.MusicLibraryAccessDenied when !DeviceInfoHelper.IsXbox => new HyperlinkButton
            {
                Content = CreateContentWithTrailingIcon(Strings.Resources.OpenPrivacySettingsButtonText),
                NavigateUri = new Uri("ms-settings:privacy-musiclibrary"),
            },
            NotificationKind.PicturesLibraryAccessDenied when !DeviceInfoHelper.IsXbox => new HyperlinkButton
            {
                Content = CreateContentWithTrailingIcon(Strings.Resources.OpenPrivacySettingsButtonText),
                NavigateUri = new Uri("ms-settings:privacy-pictures"),
            },
            NotificationKind.VideosLibraryAccessDenied when !DeviceInfoHelper.IsXbox => new HyperlinkButton
            {
                Content = CreateContentWithTrailingIcon(Strings.Resources.OpenPrivacySettingsButtonText),
                NavigateUri = new Uri("ms-settings:privacy-videos"),
            },
            NotificationKind.FrameSaved => new HyperlinkButton
            {
                Content = CreateContentWithTrailingIcon(actionContent),
                Command = actionCommand,
            },
            NotificationKind.ResumePosition => new Button
            {
                Content = Strings.Resources.GoToPosition(actionContent),
                Command = actionCommand,
            },
            _ => null
        };
    }

    private string? GetDisplayTitle(NotificationKind kind, string? title, double? numericValue)
    {
        return kind switch
        {
            NotificationKind.None => title,
            NotificationKind.MusicLibraryAccessDenied => Strings.Resources.AccessDeniedMusicLibraryTitle,
            NotificationKind.PicturesLibraryAccessDenied => Strings.Resources.AccessDeniedPicturesLibraryTitle,
            NotificationKind.VideosLibraryAccessDenied => Strings.Resources.AccessDeniedVideosLibraryTitle,
            NotificationKind.InitializationFailed => Strings.Resources.FailedToInitializeNotificationTitle,
            NotificationKind.FileOpenFailed => Strings.Resources.FailedToOpenFilesNotificationTitle,
            NotificationKind.FolderAddFailed => Strings.Resources.FailedToAddFolderNotificationTitle,
            NotificationKind.MediaLoadFailed => Strings.Resources.FailedToLoadMediaNotificationTitle,
            NotificationKind.SubtitleLoadFailed => Strings.Resources.FailedToLoadSubtitleNotificationTitle,
            NotificationKind.FrameSaveFailed => Strings.Resources.FailedToSaveFrameNotificationTitle,
            NotificationKind.FrameSaved => Strings.Resources.FrameSavedNotificationTitle,
            NotificationKind.SubtitleAdded => Strings.Resources.SubtitleAddedNotificationTitle,
            NotificationKind.PlaylistCreated => Strings.Resources.PlaylistCreatedNotificationTitle(title ?? string.Empty),
            NotificationKind.PlaylistDeleted => Strings.Resources.PlaylistDeletedNotificationTitle(title ?? string.Empty),
            NotificationKind.PlaylistRenamed => Strings.Resources.PlaylistRenamedNotificationTitle(title ?? string.Empty),
            NotificationKind.PlaylistItemsAdded when numericValue is double count => Strings.Resources.PlaylistItemsAddedNotificationTitle(count, title ?? string.Empty),
            NotificationKind.ResumePosition => Strings.Resources.ResumePositionNotificationTitle,
            _ => null,
        };
    }

    private string? GetDisplayMessage(NotificationKind kind, string? message)
    {
        return kind switch
        {
            NotificationKind.None => message,
            NotificationKind.MusicLibraryAccessDenied => Strings.Resources.AccessDeniedMessage,
            NotificationKind.PicturesLibraryAccessDenied => Strings.Resources.AccessDeniedMessage,
            NotificationKind.VideosLibraryAccessDenied => Strings.Resources.AccessDeniedMessage,
            NotificationKind.InitializationFailed => message,
            NotificationKind.FileOpenFailed => message,
            NotificationKind.FolderAddFailed => message,
            NotificationKind.MediaLoadFailed => message,
            NotificationKind.SubtitleLoadFailed => message,
            NotificationKind.FrameSaveFailed => message,
            NotificationKind.SubtitleAdded => message,
            _ => null,
        };
    }

    private InfoBarSeverity ConvertInfoBarSeverity(NotificationLevel level)
    {
        return level switch
        {
            NotificationLevel.Error => InfoBarSeverity.Error,
            NotificationLevel.Warning => InfoBarSeverity.Warning,
            NotificationLevel.Success => InfoBarSeverity.Success,
            _ => InfoBarSeverity.Informational
        };
    }

    private static StackPanel CreateContentWithTrailingIcon(string? text, string iconGlyph = "\uE8A7")
    {
        var textBlock = new TextBlock
        {
            Text = text ?? string.Empty,
        };

        var icon = new FontIcon
        {
            Margin = new Thickness(8, 1.95, 0, 0.9),
            Glyph = iconGlyph,
            FontSize = 12.0,
            MirroredWhenRightToLeft = true,
        };

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                textBlock,
                icon,
            },
        };

        return panel;
    }
}
