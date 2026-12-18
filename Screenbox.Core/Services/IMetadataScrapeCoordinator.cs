using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Contexts;
using Screenbox.Core.Models;

namespace Screenbox.Core.Services;

/// <summary>
/// Coordinates opt-in online metadata scraping for library folders against
/// <see cref="IMetadataProvider"/> implementations obtained through
/// <see cref="IMetadataProviderFactory"/>. Every entry point checks
/// <see cref="LibrarySettingsContext.MetadataEnabled"/> before doing anything else - including before
/// asking the factory for a single provider - so nothing network-capable is even constructed while
/// the feature is off. That check is the basis on which the user accepted this feature: a folder
/// name is their data, and nothing about it leaves the device until they opt in.
/// </summary>
public interface IMetadataScrapeCoordinator
{
    /// <summary>
    /// Scrapes every known library folder, reporting each one as it is reached. A
    /// no-op when the feature is disabled. A failure scraping
    /// one folder is logged and does not abort the scan of the rest.
    /// <para>
    /// This is the scan the user starts explicitly, and it REFRESHES: every eligible folder is
    /// searched again and its poster downloaded again, ignoring any result already in the scrape
    /// cache. The cache records which title matched but not the poster's URL, so trusting it would
    /// mean artwork scraped once - at whatever resolution a provider then served - could never be
    /// replaced. The rules that keep a scrape safe are unchanged: nothing runs until the feature is
    /// enabled, specials folders are skipped entirely, a season folder is searched under its parent
    /// and receives the poster but never a title, a <see cref="Enums.PosterSource.Manual"/> poster
    /// is never replaced, and no title is ever written. A refresh that finds nothing keeps the
    /// earlier cached match, since an empty answer may only mean the provider was unreachable.
    /// </para>
    /// <para>
    /// A short, fixed delay is inserted between folders that actually reach a provider over the
    /// network, to stay under the providers' documented rate limits - which is every folder except
    /// those turned away before a search (specials folders, pinned folders, folders with no searchable
    /// name). The delay honours <paramref name="ct"/>, so a
    /// cancelled scan stops promptly rather than waiting it out.
    /// </para>
    /// </summary>
    Task ScrapeLibraryAsync(IProgress<MetadataScanProgress>? progress, CancellationToken ct);

    /// <summary>
    /// Searches every enabled provider for <paramref name="query"/>, in their order, for the user to choose from: at most
    /// eight results in all, unscored and unfiltered. Nothing, without asking a provider, when online metadata is off or
    /// the query is blank.
    /// </summary>
    Task<IReadOnlyList<FoundMatch>> FindMatchesAsync(string query, CancellationToken ct);

    /// <summary>
    /// Makes <paramref name="found"/> the folder's match for good: pins it, records it in the scrape cache and applies
    /// its poster, which still never replaces one the user chose. Scans leave a pinned folder alone.
    /// </summary>
    Task PinMatchAsync(string folderPath, FoundMatch found, CancellationToken ct);

    /// <summary>Removes the folder's pin, so the next scan chooses its match again.</summary>
    Task UnpinAsync(string folderPath);
}
