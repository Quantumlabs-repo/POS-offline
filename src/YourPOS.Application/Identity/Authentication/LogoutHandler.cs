using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;
using Reasons = YourPOS.Application.Identity.IdentityAuditEvents.Reasons;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Ends the session (SECURITY.md §6.3): <c>user.logged_out</c> {reason} is saved first (D-A1), then the in-memory
/// session ends and every override/step-up grant is dropped.
/// </summary>
internal sealed class LogoutHandler(
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    UserSessionContext session,
    IOverrideGrantStore grants) : ICommandHandler<LogoutCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(LogoutCommand command, CancellationToken ct)
    {
        if (session.Session is not { } current)
        {
            return Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated);
        }

        var reason = command.Reason switch
        {
            LogoutReason.Explicit => Reasons.Explicit,
            LogoutReason.Idle => Reasons.Idle,
            LogoutReason.Forced => Reasons.Forced,
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Reason, "Unknown logout reason."),
        };

        audit.Stage(UserAudit(IdentityAuditEvents.UserLoggedOut, current.UserId, Metadata(("reason", reason))));
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

        session.EndSession();
        grants.Clear();
        return Result.Success(Unit.Value);
    }
}
