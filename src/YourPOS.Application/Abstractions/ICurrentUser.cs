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

    bool Has(string permission);
}
