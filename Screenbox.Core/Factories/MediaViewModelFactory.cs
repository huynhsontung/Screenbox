using System;
using System.Collections.Generic;
using System.Linq;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Factories;

public sealed class MediaViewModelFactory
{
    private readonly IMediaSourceFactory _sourceFactory;
    private readonly LibraryContext _libraryContext;
    private readonly object _rootsLock = new();
    private StorageLibrary? _rootsLibrary;
    private int _rootsCount = -1;
    private IReadOnlySet<string> _roots = new HashSet<string>();

    public MediaViewModelFactory(IMediaSourceFactory sourceFactory, LibraryContext libraryContext)
    {
        _sourceFactory = sourceFactory;
        _libraryContext = libraryContext;
    }

    /// <summary>
    /// Always creates a new <see cref="MediaViewModel"/> without any lookup.
    /// </summary>
    public MediaViewModel Create(IMediaSource source)
    {
        MediaViewModel media = new(source);
        Describe(media);
        return media;
    }

    /// <summary>
    /// Names a local video by its show and episode, in the same words as Discord, so no screen shows its file name.
    /// Other media keeps its name.
    /// </summary>
    public void Describe(MediaViewModel media)
    {
        if (media.MediaType != MediaPlaybackType.Video || media.Source is not IFileMediaSource { Path: { Length: > 0 } path }) return;
        try
        {
            media.Describe(MediaNames.Describe(path, VideoRoots(), _libraryContext.FolderTitles));
        }
        catch (ArgumentException)
        {
            // A path the folder walk cannot read keeps the file's own name rather than failing the whole list.
        }
    }

    /// <summary>
    /// Creates a new <see cref="MediaViewModel"/> populated from an <see cref="ExpandedMediaItem"/>.
    /// </summary>
    public MediaViewModel Create(ExpandedMediaItem item)
    {
        var vm = Create(item.Source);
        // A playlist's title for a local video loses to the show and episode, which every other screen shows.
        if (!string.IsNullOrEmpty(item.Title) && vm.Described is null)
        {
            vm.Name = item.Title;
        }

        if (item.Duration.HasValue && item.Duration.Value > TimeSpan.Zero)
        {
            vm.MediaInfo.MusicProperties.Duration = item.Duration.Value;
            vm.MediaInfo.VideoProperties.Duration = item.Duration.Value;
        }

        return vm;
    }

    /// <summary>
    /// Always creates a new <see cref="MediaViewModel"/> without any lookup.
    /// Use this when building a library snapshot.
    /// </summary>
    public MediaViewModel Create(StorageFile file)
    {
        return Create(_sourceFactory.Create(file));
    }

    /// <summary>
    /// Always creates a new <see cref="MediaViewModel"/> without any lookup.
    /// </summary>
    public MediaViewModel Create(Uri uri)
    {
        return Create(_sourceFactory.Create(uri));
    }

    /// <summary>
    /// Always creates a new <see cref="MediaViewModel"/> without any lookup.
    /// </summary>
    public MediaViewModel Create(string pathOrUri)
    {
        return Create(_sourceFactory.Create(pathOrUri));
    }

    /// <summary>
    /// Returns an existing <see cref="MediaViewModel"/> from the current library state if found,
    /// otherwise creates a new one. Callers in the library service should use <see cref="Create"/> instead.
    /// </summary>
    public MediaViewModel GetOrCreate(StorageFile file)
    {
        TryGetOrCreate(file, out MediaViewModel mediaViewModel);
        return mediaViewModel;
    }

    /// <summary>
    /// Returns an existing <see cref="MediaViewModel"/> from the current library state if found,
    /// otherwise creates a new one.
    /// </summary>
    public MediaViewModel GetOrCreate(Uri uri)
    {
        TryGetOrCreate(uri, out MediaViewModel mediaViewModel);
        return mediaViewModel;
    }

    /// <summary>
    /// Returns an existing <see cref="MediaViewModel"/> from the current library state if found,
    /// otherwise creates a new one.
    /// </summary>
    public MediaViewModel GetOrCreate(string pathOrUri)
    {
        var existing = FindByLocation(_libraryContext.Music.Songs, pathOrUri)
                       ?? FindByLocation(_libraryContext.Videos.Videos, pathOrUri);
        return existing ?? Create(pathOrUri);
    }

    public bool TryGetOrCreate(StorageFile file, out MediaViewModel mediaViewModel)
    {
        string location = file.Path;
        var existing = FindByLocation(_libraryContext.Music.Songs, location)
                       ?? FindByLocation(_libraryContext.Videos.Videos, location);
        if (existing is null)
        {
            mediaViewModel = Create(file);
            return false;
        }

        if (existing.Source is IFileMediaSource fileSource && fileSource.StorageFile is null)
            fileSource.UpdateStorageFile(file);

        mediaViewModel = existing;
        return true;
    }

    public bool TryGetOrCreate(Uri uri, out MediaViewModel mediaViewModel)
    {
        string location = uri.IsFile ? uri.LocalPath : uri.OriginalString;
        var existing = FindByLocation(_libraryContext.Music.Songs, location)
                       ?? FindByLocation(_libraryContext.Videos.Videos, location);
        if (existing is null)
        {
            mediaViewModel = Create(uri);
            return false;
        }

        mediaViewModel = existing;
        return true;
    }

    // The video library's folders, read again when the library or its number of folders changes.
    // shortcut: swapping one folder for another in a single step keeps the old set until the app restarts; those
    // files are then named as if outside the library, by their file's show name first. Watch Folders if that matters.
    private IReadOnlySet<string> VideoRoots()
    {
        StorageLibrary? library = _libraryContext.VideosStorageLibrary;
        if (library is null) return _roots;
        lock (_rootsLock)
        {
            var folders = library.Folders;
            if (!ReferenceEquals(library, _rootsLibrary) || folders.Count != _rootsCount)
            {
                _roots = new HashSet<string>(folders.Select(folder => folder.Path), StringComparer.OrdinalIgnoreCase);
                _rootsLibrary = library;
                _rootsCount = folders.Count;
            }

            return _roots;
        }
    }

    private static MediaViewModel? FindByLocation(IReadOnlyList<MediaViewModel> items, string location)
    {
        return items.FirstOrDefault(vm =>
            vm.Location.Equals(location, StringComparison.OrdinalIgnoreCase));
    }
}
