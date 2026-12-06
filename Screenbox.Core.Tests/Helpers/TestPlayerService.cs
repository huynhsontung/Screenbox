using System;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class TestPlayerService : IPlayerService
{
    private readonly Func<string[], IMediaPlayer> _initializeFactory;

    public TestPlayerService(IMediaPlayer? player = null)
        : this(_ => player ?? new TestMediaPlayer())
    {
    }

    public TestPlayerService(Func<string[], IMediaPlayer> initializeFactory)
    {
        _initializeFactory = initializeFactory;
    }

    public IMediaPlayer Initialize(string[] swapChainOptions) => _initializeFactory(swapChainOptions);

    public IPlaybackItem CreatePlaybackItem(IMediaPlayer player, IMediaSource source, params string[] options) =>
        new TestPlaybackItem(source);

    public void DisposePlayer(IMediaPlayer player) { }
}
