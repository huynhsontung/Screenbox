using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Events;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class CastControlViewModel : ObservableObject
{
    public ObservableCollection<Renderer> Renderers { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CastCommand))]
    public partial Renderer? SelectedRenderer { get; set; }

    [ObservableProperty] public partial Renderer? CastingDevice { get; set; }
    [ObservableProperty] public partial bool IsCasting { get; set; }

    /// <summary>Gets whether any device has been found and is still there.</summary>
    [ObservableProperty] public partial bool HasDevices { get; set; }

    /// <summary>
    /// Gets whether the search has gone on long enough with nothing found to say so. Discovery carries on, so a device
    /// that turns up later still appears.
    /// </summary>
    [ObservableProperty] public partial bool HasNoDevices { get; set; }

    private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(15);

    private IMediaPlayer? MediaPlayer => _playerContext.MediaPlayer;

    private readonly PlayerContext _playerContext;
    private readonly CastContext _castContext;
    private readonly ICastService _castService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _searchTimer;
    private readonly ILogger<CastControlViewModel> _logger;

    public CastControlViewModel(PlayerContext playerContext, CastContext castContext, ICastService castService,
        ILogger<CastControlViewModel> logger)
    {
        _playerContext = playerContext;
        _castContext = castContext;
        _castService = castService;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _searchTimer = _dispatcherQueue.CreateTimer();
        _logger = logger;
        Renderers = new ObservableCollection<Renderer>();
    }

    public void StartDiscovering()
    {
        if (IsCasting || MediaPlayer == null) return;

        WaitForDevices();

        var watcher = _castService.CreateRendererWatcher(MediaPlayer);
        _castContext.RendererWatcher = watcher;
        watcher.RendererFound += RendererWatcherOnRendererFound;
        watcher.RendererLost += RendererWatcherOnRendererLost;
        watcher.Start();
    }

    public void StopDiscovering()
    {
        var watcher = _castContext.RendererWatcher;
        if (watcher != null)
        {
            watcher.RendererFound -= RendererWatcherOnRendererFound;
            watcher.RendererLost -= RendererWatcherOnRendererLost;
            watcher.Stop();
            watcher.Dispose();
            _castContext.RendererWatcher = null;
        }

        SelectedRenderer = null;
        Renderers.Clear();
        HasDevices = false;
        HasNoDevices = false;
        _searchTimer.Stop();
    }

    /// <summary>Starts looking for devices afresh.</summary>
    [RelayCommand]
    private void SearchAgain()
    {
        StopDiscovering();
        StartDiscovering();
    }

    private void WaitForDevices()
    {
        HasNoDevices = false;
        _searchTimer.Debounce(OnSearchTimeUp, SearchTime);
    }

    internal void OnSearchTimeUp() => HasNoDevices = !HasDevices && !IsCasting;

    internal void AddDevice(Renderer renderer)
    {
        Renderers.Add(renderer);
        HasDevices = true;
        HasNoDevices = false;
    }

    internal void RemoveDevice(Renderer renderer)
    {
        if (!Renderers.Remove(renderer)) return;
        if (SelectedRenderer == renderer) SelectedRenderer = null;
        HasDevices = Renderers.Count > 0;

        // Give the rest of the network the same time to answer before saying there is nothing.
        if (!HasDevices) WaitForDevices();
    }

    [RelayCommand(CanExecute = nameof(CanCast))]
    private void Cast()
    {
        if (SelectedRenderer == null || MediaPlayer == null) return;
        _logger.LogInformation("Start casting. {RendererHash} {RendererType} {CanRenderAudio} {CanRenderVideo}",
            SelectedRenderer.Name.GetHashCode(),
            SelectedRenderer.Type,
            SelectedRenderer.CanRenderAudio,
            SelectedRenderer.CanRenderVideo);
        if (_castService.SetActiveRenderer(MediaPlayer, SelectedRenderer))
        {
            _castContext.ActiveRenderer = SelectedRenderer;
            CastingDevice = SelectedRenderer;
            IsCasting = true;
        }
    }

    private bool CanCast() => SelectedRenderer is { IsAvailable: true };

    [RelayCommand]
    private void StopCasting()
    {
        if (MediaPlayer == null) return;
        _logger.LogInformation("Stop casting.");
        _castService.SetActiveRenderer(MediaPlayer, null);
        _castContext.ActiveRenderer = null;
        IsCasting = false;

        // The search from before casting may still be running, and a second one would list every device twice.
        SearchAgain();
    }

    private void RendererWatcherOnRendererLost(object? sender, RendererLostEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() => RemoveDevice(e.Renderer));
    }

    private void RendererWatcherOnRendererFound(object? sender, RendererFoundEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() => AddDevice(e.Renderer));
    }
}
