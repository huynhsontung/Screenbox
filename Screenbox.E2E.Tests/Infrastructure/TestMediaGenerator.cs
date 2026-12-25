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
