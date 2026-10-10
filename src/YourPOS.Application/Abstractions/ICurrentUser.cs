namespace YourPOS.Application.Abstractions;

/// <summary>The principal a dispatched call runs as (ARCHITECTURE §9.3, SECURITY.md §6).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>True only for SystemPrincipal (R5): headless scheduled backup and the session-close backup.</summary>
    bool IsSystem { get; }

    Guid? UserId { get; }

    Guid? SessionId { get; }

    string? Username { get; }

    /// <summary>The signed-in user's role (Manager hierarchy rule, SECURITY.md §7.3); null without a user session.</summary>
    Guid? RoleId => null;

    /// <summary>The user session is locked (SECURITY.md §6.2): only unlock/logout requests are admitted.</summary>
    bool IsLocked => false;

    /// <summary>
    /// The user signed in with a temporary password (SECURITY.md §5.3, §7.3): only the password change, logout and lock
    /// requests are admitted until it is changed.
    /// </summary>
    bool MustChangePassword => false;

    bool Has(string permission);
}
