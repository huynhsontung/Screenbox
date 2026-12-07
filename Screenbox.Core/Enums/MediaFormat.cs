namespace Screenbox.Core.Enums;

/// <summary>What kind of release a metadata match is, so a film or an OVA can be told from the series.</summary>
public enum MediaFormat
{
    Unknown,
    TvSeries,
    Film,
    Ova,
    Ona,
    Special,
    Short
}

/// <summary>Reads the format names the metadata providers use.</summary>
public static class MediaFormats
{
    /// <summary>
    /// Maps AniList's <c>TV</c>, <c>TV_SHORT</c>, <c>MOVIE</c>, <c>OVA</c>, <c>ONA</c> and <c>SPECIAL</c>, and Jikan's
    /// <c>TV</c>, <c>Movie</c>, <c>OVA</c>, <c>ONA</c>, <c>Special</c> and <c>TV Special</c>. Anything else is unknown.
    /// </summary>
    public static MediaFormat Parse(string? name) =>
        name?.Replace(" ", string.Empty).Replace("_", string.Empty).ToUpperInvariant() switch
        {
            "TV" => MediaFormat.TvSeries,
            "TVSHORT" => MediaFormat.Short,
            "MOVIE" => MediaFormat.Film,
            "OVA" => MediaFormat.Ova,
            "ONA" => MediaFormat.Ona,
            "SPECIAL" or "TVSPECIAL" => MediaFormat.Special,
            _ => MediaFormat.Unknown
        };
}
