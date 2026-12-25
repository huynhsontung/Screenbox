using System.Text;

namespace Screenbox.E2E.Tests.Infrastructure;

/// <summary>
/// Generates temporary media fixtures for E2E playback tests and cleans them up on disposal.
/// </summary>
public sealed partial class TestMediaGenerator : IDisposable
{
    private readonly string _tempDirectory;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestMediaGenerator"/> class.
    /// </summary>
    public TestMediaGenerator()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"ScreenboxE2E_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    /// <summary>
    /// Creates an uncompressed 16-bit PCM mono 44.1 kHz WAV file containing a low-amplitude 440 Hz sine wave.
    /// </summary>
    /// <param name="fileNameWithoutExtension">The base name of the generated WAV file.</param>
    /// <param name="durationSeconds">The duration of the audio in seconds.</param>
    /// <returns>The full path to the generated WAV file.</returns>
    public string CreateTempWavFile(string fileNameWithoutExtension = "screenbox-e2e-test", int durationSeconds = 5)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileNameWithoutExtension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationSeconds);

        const int sampleRate = 44100;
        const short channels = 1;
        const short bitsPerSample = 16;
        const double frequencyHz = 440.0;
        const double amplitude = 0.1;

        int bytesPerSample = bitsPerSample / 8;
        int sampleCount = sampleRate * durationSeconds;
        int dataSize = sampleCount * channels * bytesPerSample;
        int byteRate = sampleRate * channels * bytesPerSample;
        short blockAlign = (short)(channels * bytesPerSample);

        string filePath = Path.Combine(_tempDirectory, $"{fileNameWithoutExtension}.wav");
        using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: false);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));

        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1); // PCM format
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);

        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);

        for (int i = 0; i < sampleCount; i++)
        {
            double sample = Math.Sin(2.0 * Math.PI * frequencyHz * i / sampleRate) * amplitude;
            short pcmValue = (short)Math.Round(sample * short.MaxValue);
            writer.Write(pcmValue);
        }

        return filePath;
    }

    /// <summary>
    /// Creates an uncompressed 24-bit RGB AVI 1.0 video file (64x64 at 10 fps) with a varying color gradient.
    /// </summary>
    /// <param name="fileNameWithoutExtension">The base name of the generated AVI file.</param>
    /// <param name="durationSeconds">The duration of the video in seconds.</param>
    /// <returns>The full path to the generated AVI file.</returns>
    public string CreateTempAviFile(string fileNameWithoutExtension = "screenbox-e2e-video", int durationSeconds = 5)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileNameWithoutExtension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationSeconds);

        const int width = 64;
        const int height = 64;
        const int fps = 10;
        const int bytesPerPixel = 3;
        const int microSecPerFrame = 1_000_000 / fps;
        const uint aviHasIndexFlag = 0x10;
        const uint aviKeyframeFlag = 0x10;

        int stride = width * bytesPerPixel;
        int frameSize = stride * height;
        int frameCount = fps * durationSeconds;

        string filePath = Path.Combine(_tempDirectory, $"{fileNameWithoutExtension}.avi");
        using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: false);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        long riffSizePos = stream.Position;
        writer.Write(0u);
        writer.Write(Encoding.ASCII.GetBytes("AVI "));

        // hdrl LIST
        writer.Write(Encoding.ASCII.GetBytes("LIST"));
        long hdrlSizePos = stream.Position;
        writer.Write(0u);
        long hdrlDataStart = stream.Position;
        writer.Write(Encoding.ASCII.GetBytes("hdrl"));

        // avih (56 bytes)
        writer.Write(Encoding.ASCII.GetBytes("avih"));
        writer.Write(56u);
        writer.Write((uint)microSecPerFrame);
        writer.Write((uint)(frameSize * fps));
        writer.Write(0u); // dwPaddingGranularity
        writer.Write(aviHasIndexFlag);
        writer.Write((uint)frameCount);
        writer.Write(0u); // dwInitialFrames
        writer.Write(1u); // dwStreams
        writer.Write((uint)frameSize);
        writer.Write((uint)width);
        writer.Write((uint)height);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);

        // strl LIST
        writer.Write(Encoding.ASCII.GetBytes("LIST"));
        long strlSizePos = stream.Position;
        writer.Write(0u);
        long strlDataStart = stream.Position;
        writer.Write(Encoding.ASCII.GetBytes("strl"));

        // strh (56 bytes)
        writer.Write(Encoding.ASCII.GetBytes("strh"));
        writer.Write(56u);
        writer.Write(Encoding.ASCII.GetBytes("vids"));
        writer.Write(Encoding.ASCII.GetBytes("DIB "));
        writer.Write(0u); // dwFlags
        writer.Write((ushort)0); // wPriority
        writer.Write((ushort)0); // wLanguage
        writer.Write(0u); // dwInitialFrames
        writer.Write(1u); // dwScale
        writer.Write((uint)fps); // dwRate
        writer.Write(0u); // dwStart
        writer.Write((uint)frameCount); // dwLength
        writer.Write((uint)frameSize); // dwSuggestedBufferSize
        writer.Write(uint.MaxValue); // dwQuality
        writer.Write(0u); // dwSampleSize
        writer.Write((short)0); // rcFrame.left
        writer.Write((short)0); // rcFrame.top
        writer.Write((short)width); // rcFrame.right
        writer.Write((short)height); // rcFrame.bottom

        // strf (40 bytes BITMAPINFOHEADER)
        writer.Write(Encoding.ASCII.GetBytes("strf"));
        writer.Write(40u);
        writer.Write(40); // biSize
        writer.Write(width); // biWidth
        writer.Write(height); // biHeight
        writer.Write((short)1); // biPlanes
        writer.Write((short)24); // biBitCount
        writer.Write(0); // biCompression (BI_RGB)
        writer.Write(frameSize); // biSizeImage
        writer.Write(0); // biXPelsPerMeter
        writer.Write(0); // biYPelsPerMeter
        writer.Write(0); // biClrUsed
        writer.Write(0); // biClrImportant

        long strlEnd = stream.Position;
        PatchChunkSize(stream, writer, strlSizePos, (uint)(strlEnd - strlDataStart));
        PatchChunkSize(stream, writer, hdrlSizePos, (uint)(strlEnd - hdrlDataStart));

        // movi LIST
        writer.Write(Encoding.ASCII.GetBytes("LIST"));
        long moviSizePos = stream.Position;
        writer.Write(0u);
        long moviDataStart = stream.Position;
        writer.Write(Encoding.ASCII.GetBytes("movi"));

        byte[] frameBytes = new byte[frameSize];
        for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            byte blue = (byte)((frameIndex * 11) % 256);
            for (int y = 0; y < height; y++)
            {
                byte green = (byte)(y * 4);
                int rowOffset = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int pixelOffset = rowOffset + (x * bytesPerPixel);
                    frameBytes[pixelOffset] = blue;
                    frameBytes[pixelOffset + 1] = green;
                    frameBytes[pixelOffset + 2] = (byte)(x * 4);
                }
            }

            writer.Write(Encoding.ASCII.GetBytes("00db"));
            writer.Write((uint)frameSize);
            writer.Write(frameBytes);
        }

        long moviEnd = stream.Position;
        PatchChunkSize(stream, writer, moviSizePos, (uint)(moviEnd - moviDataStart));

        // idx1 index chunk
        writer.Write(Encoding.ASCII.GetBytes("idx1"));
        writer.Write((uint)(frameCount * 16));
        for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            uint chunkOffset = (uint)(4 + (frameIndex * (8 + frameSize)));
            writer.Write(Encoding.ASCII.GetBytes("00db"));
            writer.Write(aviKeyframeFlag);
            writer.Write(chunkOffset);
            writer.Write((uint)frameSize);
        }

        long fileEnd = stream.Position;
        PatchChunkSize(stream, writer, riffSizePos, (uint)(fileEnd - (riffSizePos + 4)));

        return filePath;
    }

    private static void PatchChunkSize(FileStream stream, BinaryWriter writer, long sizePosition, uint size)
    {
        long currentPosition = stream.Position;
        stream.Position = sizePosition;
        writer.Write(size);
        stream.Position = currentPosition;
    }

    /// <summary>
    /// Deletes the temporary directory and all generated media fixtures.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup failures if a handle is briefly retained after process shutdown.
        }
    }
}
