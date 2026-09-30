namespace YourPOS.Application.Security;

/// <summary>Immutable snapshot of the signed-in user (SECURITY.md §6.1). Permission changes apply at next login.</summary>
public sealed record UserSession(
    Guid SessionId,
    Guid UserId,
    string Username,
    IReadOnlySet<string> Permissions);
