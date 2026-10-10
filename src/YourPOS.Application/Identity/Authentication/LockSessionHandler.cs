using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;
using Reasons = YourPOS.Application.Identity.IdentityAuditEvents.Reasons;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Locks the session (SECURITY.md §6.2): <c>session.locked</c> {reason} is saved, then the session is locked (D-A1).
/// Locking an already locked session is a no-op (nothing saved or audited).
/// </summary>
internal sealed class LockSessionHandler(
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    UserSessionContext session) : ICommandHandler<LockSessionCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(LockSessionCommand command, CancellationToken ct)
    {
        if (session.Session is not { } current)
        {
            return Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated);
        }

        if (session.IsLocked)
        {
            return Result.Success(Unit.Value);
        }

        var reason = command.Reason switch
        {
            SessionLockReason.Manual => Reasons.Manual,
            SessionLockReason.Idle => Reasons.Idle,
            SessionLockReason.WindowsLock => Reasons.WindowsLock,
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Reason, "Unknown lock reason."),
        };

        audit.Stage(UserAudit(IdentityAuditEvents.SessionLocked, current.UserId, Metadata(("reason", reason))));
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        session.Lock();
        return Result.Success(Unit.Value);
    }
}
