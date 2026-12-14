using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubSubtitleService : ISubtitleService
{
    public IReadOnlyList<StorageFile> SubtitlesToReturn { get; set; } = Array.Empty<StorageFile>();
    public int PreferredIndexToReturn { get; set; } = -1;

    public Task<IReadOnlyList<StorageFile>> FindSubtitlesForFileAsync(
        StorageFile sourceFile,
        StorageFileQueryResult? neighboringFilesQuery = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(SubtitlesToReturn);

    public int FindPreferredSubtitleIndex(IReadOnlyList<SubtitleTrack> subtitleTracks, string preferredLanguages) =>
        PreferredIndexToReturn;
}
