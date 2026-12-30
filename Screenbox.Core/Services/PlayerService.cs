using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Messaging;
using LibVLCSharp.Shared;
using Microsoft.Extensions.Logging;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Playback;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.AccessCache;

namespace Screenbox.Core.Services;

public sealed partial class PlayerService : IPlayerService
{
    private readonly VlcDialogHandler _vlcDialogHandler;
    private readonly IMediaSourceFactory _mediaSourceFactory;
    private readonly ILogger<PlayerService> _logger;
    private readonly ILogger _vlcLogger;
    private readonly bool _useFal;
    private readonly Dictionary<string, int> _tokenReferences = new();
    private readonly HashSet<string> _futureAccessTokens = new();

    public PlayerService(
        IMediaSourceFactory mediaSourceFactory,
        ILogger<PlayerService> logger,
        ILogger<LibVLC> vlcLogger)
    {
        _vlcDialogHandler = new VlcDialogHandler(WeakReferenceMessenger.Default, logger);
        _mediaSourceFactory = mediaSourceFactory;
        _logger = logger;
        _vlcLogger = vlcLogger;

        // FutureAccessList is preferred because it can handle network StorageFiles
        // If FutureAccessList is somehow unavailable, SharedStorageAccessManager will be the fallback
        _useFal = true;

        try
        {
            // Clear FA periodically because of 1000 items limit 
            // Delete any entries with "media" metadata to avoid hitting the limit with stale entries
            var tokensToRemove = StorageApplicationPermissions.FutureAccessList.Entries
                .Where(entry => entry.Metadata == "media")
                .Select(entry => entry.Token)
                .ToList();
            foreach (var token in tokensToRemove)
            {
                StorageApplicationPermissions.FutureAccessList.Remove(token);
            }
        }
        catch (Exception)   // FileNotFoundException
        {
            // FutureAccessList is not available
            _useFal = false;
        }
    }

    public IMediaPlayer Initialize(string[] swapChainOptions)
    {
        LibVLC lib = InitializeLibVlc(swapChainOptions);
        VlcMediaPlayer mediaPlayer = new(lib);
        return mediaPlayer;
    }

    public IPlaybackItem CreatePlaybackItem(IMediaPlayer player, IMediaSource source, params string[] options)
    {
        if (player is not VlcMediaPlayer vlcMediaPlayer)
            throw new NotSupportedException("Only VlcMediaPlayer is supported");
        Media media = CreateMedia(vlcMediaPlayer, source, options);
        return new VlcPlaybackItem(source, media, DisposeMedia, _mediaSourceFactory);
    }

    public void DisposePlayer(IMediaPlayer player)
    {
        if (player is VlcMediaPlayer vlcMediaPlayer)
        {
            vlcMediaPlayer.VlcPlayer.Dispose();
            vlcMediaPlayer.LibVlc.Dispose();
        }
    }

    private Media CreateMedia(VlcMediaPlayer player, IMediaSource source, params string[] options)
    {
        return source switch
        {
            IFileMediaSource fileSource => fileSource.TryGetStorageFile(out StorageFile? storageFile)
                ? CreateMedia(player, storageFile, options)
                : CreateMedia(player, fileSource.Path, options),
            IUriMediaSource uriSource =>
                CreateMedia(player, uriSource.Uri, options),
            _ => throw new ArgumentOutOfRangeException(nameof(source), $"Unsupported media source type: {source.GetType().Name}")
        };
    }

    private Media CreateMedia(VlcMediaPlayer player, string str, params string[] options)
    {
        if (Uri.TryCreate(str, UriKind.Absolute, out var uri))
        {
            return CreateMedia(player, uri, options);
        }

        return new Media(player.LibVlc, str, FromType.FromPath, options);
    }

    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    private Media CreateMedia(VlcMediaPlayer player, IStorageFile file, params string[] options)
    {
        // NOTE: There have been reports of network locations not working when using the URI approach.
        // Optimization is disable until we can confirm that the issue is resolved in newer versions of LibVLC and/or Windows.
        if (file is StorageFile storageFile
            && storageFile.Provider.Id.Equals("network", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(storageFile.Path)
            && !_useFal
            && Uri.TryCreate(storageFile.Path, UriKind.Absolute, out var uri))
        {
            // Optimization for network files. Avoid having to deal with WinRT quirks.
            return CreateMedia(player, uri, options);
        }

        string token = IncrementRefCount(file);
        string mrl = "winrt://" + token;
        return new Media(player.LibVlc, mrl, FromType.FromLocation, options);
    }

    private Media CreateMedia(VlcMediaPlayer player, Uri uri, params string[] options)
    {
        return new Media(player.LibVlc, uri, options);
    }

    private void DisposeMedia(Media media)
    {
        string mrl = media.Mrl;
        if (mrl.StartsWith("winrt://"))
        {
            string token = mrl.Substring(8);
            try
            {
                DecrementRefCount(token);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to release a playback access token.");
            }
        }

        media.Dispose();
    }

    private string IncrementRefCount(IStorageFile file)
    {
        bool useFutureAccessList = _useFal;
        string token;
        if (useFutureAccessList)
        {
            try
            {
                token = StorageApplicationPermissions.FutureAccessList.Add(file, "media");
            }
            catch (Exception e)
            {
                // FutureAccessList is capped at 1,000 entries and never evicts entries on its own.
                // Fall back to SharedStorageAccessManager so local playback keeps working when it is full.
                _logger.LogWarning(e, "Failed to add a playback token to FutureAccessList; falling back to SharedStorageAccessManager.");
                useFutureAccessList = false;
                token = SharedStorageAccessManager.AddFile(file);
            }
        }
        else
        {
            token = SharedStorageAccessManager.AddFile(file);
        }

        lock (_tokenReferences)
        {
            if (_tokenReferences.TryGetValue(token, out int refCount))
                _tokenReferences[token] = refCount + 1;
            else
            {
                _tokenReferences[token] = 1;
                if (useFutureAccessList)
                    _futureAccessTokens.Add(token);
            }
        }

        return token;
    }

    private void DecrementRefCount(string token)
    {
        lock (_tokenReferences)
        {
            if (_tokenReferences.TryGetValue(token, out int refCount) && refCount > 1)
                _tokenReferences[token] = refCount - 1;
            else
            {
                _tokenReferences.Remove(token);

                if (_futureAccessTokens.Remove(token))
                {
                    StorageApplicationPermissions.FutureAccessList.Remove(token);
                }
                else
                {
                    SharedStorageAccessManager.RemoveFile(token);
                }
            }
        }
    }

    private LibVLC InitializeLibVlc(string[] swapChainOptions)
    {
        List<string> options = new(swapChainOptions.Length + 4)
        {
#if DEBUG
            "--verbose=3",
#else
            "--verbose=0",
#endif
            "--aout=winstore",
            //"--sout-chromecast-conversion-quality=0",
            "--no-osd"
        };
        options.AddRange(swapChainOptions);
#if DEBUG
        LibVLC libVlc = new(true, false, options.ToArray());
#else
        LibVLC libVlc = new(false, false, options.ToArray());
#endif
        libVlc.Log += OnLibVlcLog;
        _vlcDialogHandler.Attach(libVlc);
        return libVlc;
    }

    private void OnLibVlcLog(object? sender, LogEventArgs e)
    {
        LogVlcMessage(_vlcLogger, e.Module ?? "", e.Level, e.Message);
    }

    [LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Debug, Message = "{Module}: {VlcLogLevel}: {Message}")]
    private static partial void LogVlcMessage(ILogger logger, string module, LibVLCSharp.Shared.LogLevel vlcLogLevel, string message);
}
