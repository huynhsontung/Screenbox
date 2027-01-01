using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Screenbox.Lively.Helpers;
using Screenbox.Lively.Models;
using Screenbox.Lively.Models.Serialization;
using Screenbox.Lively.Services;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System;

namespace Screenbox.Lively.ViewModels;

public partial class LivelyWallpaperPlayerViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<LivelyWallpaperModel?>>,
    IRecipient<QueueCurrentItemChangedMessage>,
    IRecipient<QueuePlaybackStateChangedMessage>
{
    public event EventHandler? TrackUpdateRequested;

    [ObservableProperty] public partial LivelyWallpaperModel? Source { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; set; }

    private MediaViewModel? Media
    {
        get => _media;
        set
        {
            if (_media == value) return;
            var oldValue = _media;
            _media = value;
            if (oldValue != null)
                oldValue.PropertyChanged -= MediaOnPropertyChanged;

            if (value != null)
                value.PropertyChanged += MediaOnPropertyChanged;
        }
    }

    private MediaViewModel? _media;

    private readonly ILivelyWallpaperService _livelyService;
    private readonly PlayerSettingsContext _playerSettings;
    private readonly IMediaThumbnailService _thumbnailService;
    private readonly DispatcherQueueTimer _timer;

    public LivelyWallpaperPlayerViewModel(
        ILivelyWallpaperService livelyService,
        PlayerSettingsContext playerSettings,
        IMediaThumbnailService thumbnailService)
    {
        _livelyService = livelyService;
        _playerSettings = playerSettings;
        _thumbnailService = thumbnailService;
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();

        Messenger.Register<PropertyChangedMessage<LivelyWallpaperModel?>>(this);
        Messenger.Register<QueueCurrentItemChangedMessage>(this);
        Messenger.Register<QueuePlaybackStateChangedMessage>(this);
    }

    public void Receive(PropertyChangedMessage<LivelyWallpaperModel?> message)
    {
        Source = message.NewValue;
    }

    public void Receive(QueueCurrentItemChangedMessage message)
    {
        Media = message.Value;
        TrackUpdateRequested?.Invoke(this, EventArgs.Empty);
    }

    public void Receive(QueuePlaybackStateChangedMessage message)
    {
        IsPlaying = message.State.IsPlaying;
    }

    private void MediaOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MediaViewModel.Name) or nameof(MediaViewModel.MainArtist))
        {
            _timer.Debounce(() => TrackUpdateRequested?.Invoke(this, EventArgs.Empty), TimeSpan.FromMilliseconds(50));
        }
    }

    public void SendError(string title, string message)
    {
        Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, title: title, message: message));
    }

    public async Task LoadAsync()
    {
        var allVisualizers = await _livelyService.GetAvailableVisualizersAsync();
        var activeVisualizerPath = _playerSettings.LivelyActivePath;

        var selectedVisualizer =
            allVisualizers.FirstOrDefault(visualizer =>
                visualizer.Path.Equals(activeVisualizerPath, StringComparison.OrdinalIgnoreCase));

        Source = selectedVisualizer;
        LoadMedia();
    }

    public async Task NavigatePage(WebView2 webView)
    {
        if (Source is null || webView.CoreWebView2 == null)
            return;

        if (string.IsNullOrEmpty(Source.Path) || string.IsNullOrEmpty(Source.Model.FileName))
        {
            webView.CoreWebView2.Navigate("about:blank");
        }
        else
        {
            var htmlPath = Path.Combine(Source.Path, Source.Model.FileName);
            webView.NavigateToLocalPath(htmlPath);
            await UpdateCurrentTrack(webView);
        }
    }

    // Ref: https://github.com/rocksdanister/lively/wiki/Web-Guide-IV-:-Interaction#controls
    public async Task UpdateLivelyProperties(WebView2 webView)
    {
        if (Source is null)
            return;

        var functionName = "livelyPropertyListener";
        var propertyPath = Path.Combine(Source.Path, "LivelyProperties.json");

        string jsonString;
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(propertyPath);
            jsonString = await FileIO.ReadTextAsync(file);
        }
        catch (Exception)
        {
            return;
        }

        var jsonOptions = new JsonDocumentOptions { AllowTrailingCommas = true };
        using var jsonDocument = JsonDocument.Parse(jsonString, jsonOptions);
        var jsonElement = jsonDocument.RootElement;

        foreach (var item in jsonElement.EnumerateObject())
        {
            if (!item.Value.TryGetProperty("type", out var typeToken) ||
                !item.Value.TryGetProperty("value", out var valueToken))
                continue;

            if (typeToken.ValueKind == JsonValueKind.Null || valueToken.ValueKind == JsonValueKind.Null)
                continue;

            switch (typeToken.GetString())
            {
                case "slider":
                    if (valueToken.ValueKind == JsonValueKind.Number && valueToken.TryGetDouble(out double sliderValue))
                    {
                        await webView.ExecuteScriptFunctionAsync(functionName, item.Name, sliderValue);
                    }
                    break;
                case "dropdown":
                    if (valueToken.ValueKind == JsonValueKind.Number && valueToken.TryGetInt32(out int dropdownValue))
                    {
                        await webView.ExecuteScriptFunctionAsync(functionName, item.Name, dropdownValue);
                    }
                    break;
                case "checkbox":
                    if (valueToken.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        await webView.ExecuteScriptFunctionAsync(functionName, item.Name, valueToken.GetBoolean());
                    }
                    break;
                case "color":
                    if (valueToken.ValueKind == JsonValueKind.String)
                    {
                        await webView.ExecuteScriptFunctionAsync(functionName, item.Name, valueToken.GetString());
                    }
                    break;
                case "textbox":
                    if (valueToken.ValueKind == JsonValueKind.String)
                    {
                        await webView.ExecuteScriptFunctionAsync(functionName, item.Name, valueToken.GetString());
                    }
                    break;
                case "folderDropdown":
                    if (item.Value.TryGetProperty("folder", out var folderToken) &&
                        folderToken.ValueKind == JsonValueKind.String &&
                        valueToken.ValueKind == JsonValueKind.String)
                    {
                        var relativePath = Path.Combine(folderToken.GetString() ?? string.Empty,
                            valueToken.GetString() ?? string.Empty);
                        var filePath = Path.Combine(Source.Path, relativePath);
                        await webView.ExecuteScriptFunctionAsync(functionName, item.Name,
                            File.Exists(filePath) ? relativePath : null);
                    }
                    break;
                case "button":
                case "label":
                    // Ignore, user action only.
                    break;
            }
        }
    }

    // Ref: https://github.com/rocksdanister/lively/wiki/Web-Guide-V-:-System-Data#--pause-event
    public async Task UpdatePauseState(WebView2 webView, bool isPaused)
    {
        if (Source is null || !Source.IsPauseNotify)
            return;

        var obj = new LivelyPlaybackStateModel()
        {
            IsPaused = isPaused
        };
        await webView.ExecuteScriptFunctionAsync("livelyWallpaperPlaybackChanged", obj);
    }

    // Ref: https://github.com/rocksdanister/lively/wiki/Web-Guide-V-:-System-Data#--system-nowplaying
    public async Task UpdateCurrentTrack(WebView2 webView)
    {
        if (Source is null || Media == null || webView.CoreWebView2 == null ||
            webView.CoreWebView2.IsSuspended || !Source.IsMusic)
            return;

        var model = new LivelyMusicModel
        {
            Title = Media.Name,
            Artist = Media.MainArtist?.Name ?? string.Empty,
            // Optional: Complete the mapping.
        };

        if (Media.Thumbnail != null)
        {
            using var thumbnailSource = await _thumbnailService.GetThumbnailStreamAsync(Media.Source);
            var base64 = thumbnailSource != null ? await ReadToBase64Async(thumbnailSource) : string.Empty;
            model.Thumbnail = base64;
        }

        await webView.ExecuteScriptFunctionAsync("livelyCurrentTrack", JsonSerializer.Serialize(model, LivelyJsonContext.Default.LivelyMusicModel));
    }

    private void LoadMedia()
    {
        QueueSession reply = Messenger.Send(new QueueRequestMessage());
        Media = reply.CurrentItem?.Media;
        IsPlaying = Messenger.Send(new QueuePlaybackStateRequestMessage()).IsPlaying;
    }

    private static async Task<string> ReadToBase64Async(IRandomAccessStream source)
    {
        using var stream = source.CloneStream();

        var buffer = new byte[stream.Size];
        await stream.ReadAsync(buffer.AsBuffer(), (uint)stream.Size, InputStreamOptions.None);
        return Convert.ToBase64String(buffer);
    }
}
