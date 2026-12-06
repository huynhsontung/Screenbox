namespace Screenbox.Core.Enums;

/// <summary>
/// Classifies failures encountered while browsing a network location.
/// </summary>
public enum NetworkBrowseErrorKind
{
    None = 0,
    Timeout = 1,
    Unreachable = 2,
    AuthenticationFailed = 3,
    InvalidSource = 4,
    Unknown = 5
}
