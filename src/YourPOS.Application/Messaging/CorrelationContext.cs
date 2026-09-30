using YourPOS.Application.Security;

namespace YourPOS.Application.Messaging;

/// <summary>
/// Per-dispatch context (scoped: one per dispatcher call). Infrastructure reads <see cref="CorrelationId"/> for
/// audit rows and the UI shows it for <c>Unexpected</c> errors (ARCHITECTURE §13.3, §14).
/// </summary>
public interface ICorrelationContext
{
    /// <summary>The id of the current dispatch; <see cref="Guid.Empty"/> before CorrelationBehavior has run.</summary>
    Guid CorrelationId { get; }

    /// <summary>The command or query type name of the current dispatch (never its payload).</summary>
    string? RequestName { get; }
}

/// <summary>What AuthorizationBehavior decided for the current dispatch (scoped).</summary>
public interface IAuthorizationContext
{
    /// <summary>
    /// The manager-override or step-up grant consumed to admit this dispatch, if any. Handlers copy
    /// <see cref="OverrideGrant.ApproverUserId"/> into the audit row (SECURITY.md §6.5 step 5).
    /// </summary>
    OverrideGrant? ConsumedOverride { get; }
}

/// <summary>Scoped holder behind <see cref="ICorrelationContext"/> and <see cref="IAuthorizationContext"/>.</summary>
internal sealed class DispatchContext : ICorrelationContext, IAuthorizationContext
{
    public Guid CorrelationId { get; set; }

    public string? RequestName { get; set; }

    public OverrideGrant? ConsumedOverride { get; set; }
}
