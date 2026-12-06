using Screenbox.Core.Enums;

namespace Screenbox.Core.Models;

/// <summary>
/// Input payload used to create or update a <see cref="NetworkSource"/>.
/// Passwords are stored exclusively in the credential vault and never persisted in SQLite.
/// </summary>
public sealed record NetworkSourceInput(
    string? Id,
    string Name,
    NetworkProtocol Protocol,
    string Host,
    string ShareOrPath,
    int? Port,
    string? Username,
    string? Password,
    bool IsPinned);
