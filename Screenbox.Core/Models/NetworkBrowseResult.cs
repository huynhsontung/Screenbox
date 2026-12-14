using System;
using System.Collections.Generic;
using Screenbox.Core.Enums;

namespace Screenbox.Core.Models;

/// <summary>
/// Result of browsing a <see cref="BrowseTarget"/>, including entries or structured error classification.
/// </summary>
public sealed record NetworkBrowseResult(
    IReadOnlyList<BrowseEntry> Entries,
    NetworkBrowseErrorKind ErrorKind = NetworkBrowseErrorKind.None,
    string? ErrorMessage = null)
{
    /// <summary>
    /// Gets a value indicating whether the browse operation succeeded without error.
    /// </summary>
    public bool IsSuccess => ErrorKind == NetworkBrowseErrorKind.None;

    /// <summary>
    /// Creates a successful <see cref="NetworkBrowseResult"/> with the supplied entries.
    /// </summary>
    public static NetworkBrowseResult Success(IReadOnlyList<BrowseEntry> entries) =>
        new(entries);

    /// <summary>
    /// Creates a failed <see cref="NetworkBrowseResult"/> with an empty entry list.
    /// </summary>
    public static NetworkBrowseResult Failure(NetworkBrowseErrorKind errorKind, string? errorMessage = null) =>
        new(Array.Empty<BrowseEntry>(), errorKind, errorMessage);
}
