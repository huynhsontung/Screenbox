using System;
using System.Threading;
using System.Threading.Tasks;
using LibVLCSharp.Shared;

namespace Screenbox.Core.Playback;

/// <summary>Re-encodes a file's audio as stereo AAC with the app's own LibVLC, for clips shared where Dolby or DTS won't play.</summary>
internal static class ClipAudioConverter
{
    /// <summary>
    /// Writes the first audio track of <paramref name="inputPath"/> to <paramref name="outputPath"/> as an MP4 holding only
    /// stereo AAC at 192 kb/s and 48 kHz. Reads the whole input from its start, so the output starts with its first frame.
    /// </summary>
    /// <returns>Whether VLC finished without an error.</returns>
    public static async Task<bool> ToAacAsync(LibVLC libVlc, string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        // Forward slashes: the sout chain treats backslashes inside quotes as escapes.
        string sout = $"#transcode{{acodec=mp4a,ab=192,channels=2,samplerate=48000}}:std{{access=file,mux=mp4,dst='{outputPath.Replace('\\', '/')}'}}";
        using Media media = new(libVlc, inputPath, FromType.FromPath, ":no-sout-video", ":no-sout-spu", ":no-sout-all", ":sout=" + sout);
        using MediaPlayer player = new(media);
        TaskCompletionSource<bool> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        player.EndReached += (_, _) => done.TrySetResult(true);
        player.EncounteredError += (_, _) => done.TrySetResult(false);
        using CancellationTokenRegistration cancel = cancellationToken.Register(() => done.TrySetCanceled(cancellationToken));
        try
        {
            if (!player.Play()) return false;
            return await done.Task.WaitAsync(TimeSpan.FromMinutes(10), cancellationToken);
        }
        finally
        {
            // LibVLC must not be stopped from one of its own event callbacks.
            await Task.Run(player.Stop);
        }
    }
}
