using System;
using System.Diagnostics.CodeAnalysis;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Windows.Storage;

namespace Screenbox.Core.MediaSources;

public class FileMediaSource : IFileMediaSource
{
    private StorageFile? _pinnedFile;
    private WeakReference<StorageFile>? _weakFile;
    private string? _token;

    public string Location => Path;

    public string Path { get; }

    public string FileType { get; private set; }

    public string Name { get; private set; }

    public MediaPlaybackType MediaType { get; }

    public bool TryGetStorageFile([NotNullWhen(true)] out StorageFile? file)
    {
        if (_pinnedFile is { } pinned)
        {
            file = pinned;
            return true;
        }

        if (_weakFile is { } weak && weak.TryGetTarget(out StorageFile? cached))
        {
            file = cached;
            return true;
        }

        file = null;
        return false;
    }

    public string? Token
    {
        get => _token;
        set
        {
            _token = value;
            if (!string.IsNullOrEmpty(value) &&
                _pinnedFile is null &&
                _weakFile is { } weak &&
                weak.TryGetTarget(out StorageFile? file))
            {
                _pinnedFile = file;
                _weakFile = null;
            }
        }
    }

    public FileMediaSource(StorageFile file)
    {
        _pinnedFile = file;
        Path = file.Path;
        FileType = file.FileType;
        Name = file.Name;
        MediaType = FilesHelpers.GetMediaTypeForFile(file);
    }

    public FileMediaSource(string path, string? token = null)
    {
        Path = path;
        FileType = System.IO.Path.GetExtension(path);
        Name = System.IO.Path.GetFileName(path);
        MediaType = FilesHelpers.GetMediaTypeForExtension(FileType);
        _token = token;
    }

    public void UpdateStorageFile(StorageFile file)
    {
        // Pin if already pinned, pathless, or token-backed (external file needing synchronous winrt:// playback);
        // otherwise cache weakly so GC can reclaim the WinRT COM proxy once active callers finish.
        if (_pinnedFile is not null || string.IsNullOrEmpty(Path) || !string.IsNullOrEmpty(_token))
        {
            _pinnedFile = file;
            _weakFile = null;
        }
        else
        {
            _weakFile = new WeakReference<StorageFile>(file);
        }

        Name = file.Name;
        FileType = file.FileType;
    }

    public void ReleaseStorageFile()
    {
        if (_pinnedFile is null || string.IsNullOrEmpty(Path) || !string.IsNullOrEmpty(_token))
        {
            return;
        }

        _weakFile = new WeakReference<StorageFile>(_pinnedFile);
        _pinnedFile = null;
    }

    public override string ToString() => Location;
}
