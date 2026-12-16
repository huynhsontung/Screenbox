using Screenbox.Core.Enums;
using Screenbox.Core.Services;

namespace Screenbox.Core.Contexts;

/// <summary>
/// Observable state holder for media library indexing, removable storage scanning,
/// and collection sorting preferences.
/// </summary>
public sealed partial class LibrarySettingsContext : SettingsContextBase<LibrarySettingsContext>
{
    private const string UseIndexerKey = "Libraries/UseIndexer";
    private const string SearchRemovableStorageKey = "Libraries/SearchRemovableStorage";
    private const string PersistentSongsSortOrderKey = "Values/Songs/SortOrder";
    private const string PersistentAlbumsSortOrderKey = "Values/Albums/SortOrder";
    private const string MetadataEnabledKey = "Metadata/Enabled";
    private const string MetadataUseAniListKey = "Metadata/UseAniList";
    private const string MetadataUseJikanKey = "Metadata/UseJikan";
    private const string MetadataUseTmdbKey = "Metadata/UseTmdb";
    private const string MetadataTmdbApiKeyKey = "Metadata/TmdbApiKey";
    private const string VideosOtherFoldersCollapsedKey = "Videos/OtherFoldersCollapsed";
    private const string MusicOtherFoldersCollapsedKey = "Music/OtherFoldersCollapsed";

    /// <summary>Online metadata is opt-in: nothing is looked up until the user turns this and a source on.</summary>
    public bool MetadataEnabled
    {
        get => Get(MetadataEnabledKey, false);
        set => Set(MetadataEnabledKey, value);
    }

    public bool MetadataUseAniList
    {
        get => Get(MetadataUseAniListKey, false);
        set => Set(MetadataUseAniListKey, value);
    }

    public bool MetadataUseJikan
    {
        get => Get(MetadataUseJikanKey, false);
        set => Set(MetadataUseJikanKey, value);
    }

    public bool MetadataUseTmdb
    {
        get => Get(MetadataUseTmdbKey, false);
        set => Set(MetadataUseTmdbKey, value);
    }

    public string TmdbApiKey
    {
        get => Get(MetadataTmdbApiKeyKey, string.Empty);
        set => Set(MetadataTmdbApiKeyKey, value);
    }

    public bool VideosOtherFoldersCollapsed
    {
        get => Get(VideosOtherFoldersCollapsedKey, false);
        set => Set(VideosOtherFoldersCollapsedKey, value);
    }

    public bool MusicOtherFoldersCollapsed
    {
        get => Get(MusicOtherFoldersCollapsedKey, false);
        set => Set(MusicOtherFoldersCollapsedKey, value);
    }

    public bool UseIndexer
    {
        get => Get(UseIndexerKey, true);
        set => Set(UseIndexerKey, value);
    }

    public bool SearchRemovableStorage
    {
        get => Get(SearchRemovableStorageKey, true);
        set => Set(SearchRemovableStorageKey, value);
    }

    public SongSortOrder SongsSortOrder
    {
        get => Get(PersistentSongsSortOrderKey, SongSortOrder.Title);
        set => Set(PersistentSongsSortOrderKey, value);
    }

    public AlbumSortOrder AlbumsSortOrder
    {
        get => Get(PersistentAlbumsSortOrderKey, AlbumSortOrder.Title);
        set => Set(PersistentAlbumsSortOrderKey, value);
    }

    public LibrarySettingsContext(ISettingsStorage storage) : base(storage)
    {
    }
}
