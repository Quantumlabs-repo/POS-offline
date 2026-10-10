namespace YourPOS.Application.Security;

/// <summary>
/// Immutable snapshot of the signed-in user (SECURITY.md §6.1). Permission and role changes apply at the next login.
/// The mutable session state (locked, must change password, preferred language) lives in <see cref="UserSessionContext"/>.
/// </summary>
public sealed record UserSession(
    Guid SessionId,
    Guid UserId,
    string Username,
    IReadOnlySet<string> Permissions)
{
    /// <summary>Shown in the shell and on the lock screen. Defaults to the username.</summary>
    public string DisplayName { get; init; } = Username;

    /// <summary>The user's role at login (Manager hierarchy rule, SECURITY.md §7.3). Empty for test sessions.</summary>
    public Guid RoleId { get; init; }

    /// <summary>When the login succeeded (UTC, from IClock).</summary>
    public DateTimeOffset AuthenticatedAtUtc { get; init; }
}
