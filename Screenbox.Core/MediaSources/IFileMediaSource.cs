using System.Diagnostics.CodeAnalysis;
using Windows.Storage;

namespace Screenbox.Core.MediaSources;

/// <summary>
/// Represents a media source backed by a local or network file.
/// Can be backed by an eager <see cref="Windows.Storage.StorageFile"/> or a lazily resolved file path.
/// </summary>
public interface IFileMediaSource : IMediaSource
{
    /// <summary>
    /// Gets the absolute path of the file on disk or network.
    /// </summary>
    string Path { get; }

    /// <summary>
    /// Gets the file extension, including the leading period (e.g., ".mp4").
    /// </summary>
    string FileType { get; }

    /// <summary>
    /// Gets or sets the access token (e.g. from MRU or FutureAccessList) used to restore access to this file across app sessions.
    /// </summary>
    string? Token { get; set; }

    /// <summary>
    /// Attempts to retrieve the cached <see cref="Windows.Storage.StorageFile"/> without triggering I/O.
    /// For re-resolvable library files, the cached reference may be weakly held and reclaimed by GC at any time;
    /// callers must use the returned <paramref name="file"/> local rather than calling this method repeatedly.
    /// </summary>
    bool TryGetStorageFile([NotNullWhen(true)] out StorageFile? file);

    /// <summary>
    /// Updates the cached <see cref="Windows.Storage.StorageFile"/> instance.
    /// </summary>
    void UpdateStorageFile(StorageFile file);

    /// <summary>
    /// Releases any strong reference to the cached <see cref="Windows.Storage.StorageFile"/>
    /// when the file can be re-resolved from its <see cref="Path"/>, allowing the WinRT proxy
    /// to be garbage-collected while keeping a weak reference for short-term reuse.
    /// </summary>
    void ReleaseStorageFile();
}
