using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;
using Reasons = YourPOS.Application.Identity.IdentityAuditEvents.Reasons;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// The signed-in user re-enters their password to resume a locked session (SECURITY.md §6.2, D-A8). Failures count
/// against the user's lockout counter and write <c>user.login_failed</c> {flow: unlock} through ISecurityCounterWriter
/// (R4); success saves <c>session.unlocked</c> (plus rehash/counter reset), then unlocks.
/// </summary>
internal sealed class UnlockSessionHandler(
    IUserRepository users,
    IPasswordHasher hasher,
    ISecurityCounterWriter counters,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    UserSessionContext session,
    IClock clock,
    ILoggerFactory loggerFactory) : ICommandHandler<UnlockSessionCommand, Unit>
{
    private const string Flow = "unlock";
    private readonly ILogger _logger = loggerFactory.CreateLogger(AuthenticationLog.Category);

    public async Task<Result<Unit>> HandleAsync(UnlockSessionCommand command, CancellationToken ct)
    {
        if (session.Session is not { } current)
        {
            return Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated);
        }

        if (!session.IsLocked)
        {
            return BusinessRule(IdentityErrorCodes.SessionNotLocked);
        }

        if (await users.GetAsync(current.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserNotFound();
        }

        var now = clock.UtcNow;
        var metadata = Metadata(("flow", Flow), ("username", user.Username.Value));
        if (LockoutPolicy.IsLocked(user.LockedUntil, now))
        {
            metadata["reason"] = Reasons.LockedOut;
            return await FailAsync(AuditOnly(user.Id, metadata), user.Id, Reasons.LockedOut,
                Locked(IdentityErrorCodes.AccountLocked, user.LockedUntil!.Value), ct).ConfigureAwait(false);
        }

        var password = PasswordPolicy.Normalize(command.Password.Reveal());
        var verification = await hasher.VerifyAsync(password, user.PasswordHash, ct).ConfigureAwait(false);
        if (verification == PasswordVerificationResult.UnsupportedFormat)
        {
            AuthenticationLog.UnsupportedHashFormat(_logger, "user", user.Id);
            metadata["reason"] = Reasons.UnsupportedHashFormat;
            return await FailAsync(AuditOnly(user.Id, metadata), user.Id, Reasons.UnsupportedHashFormat,
                BusinessRule(IdentityErrorCodes.InvalidCredentials), ct).ConfigureAwait(false);
        }

        if (!IsVerified(verification))
        {
            metadata["reason"] = Reasons.InvalidPassword;
            var write = UserFailure(user, now, IdentityAuditEvents.UserLoginFailed, metadata);
            if (write.Values?.LockedUntil is { } until)
            {
                AuthenticationLog.LockoutStarted(_logger, "user", user.Id, until);
            }

            return await FailAsync(write, user.Id, Reasons.InvalidPassword, BusinessRule(IdentityErrorCodes.InvalidCredentials), ct).ConfigureAwait(false);
        }

        if (!user.IsActive)
        {
            metadata["reason"] = Reasons.AccountDisabled;
            return await FailAsync(AuditOnly(user.Id, metadata), user.Id, Reasons.AccountDisabled,
                BusinessRule(IdentityErrorCodes.AccountDisabled), ct).ConfigureAwait(false);
        }

        await ApplyVerifiedAsync(user, password, verification, hasher, now, ct).ConfigureAwait(false);
        audit.Stage(UserAudit(IdentityAuditEvents.SessionUnlocked, user.Id, Metadata(("sessionId", current.SessionId))));
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        session.Unlock();
        return Result.Success(Unit.Value);
    }

    private static SecurityCounterWrite AuditOnly(Guid userId, Dictionary<string, object?> metadata)
        => AuthenticationSupport.AuditOnly(SecurityCounterKinds.FailedLogin, userId, UserAudit(IdentityAuditEvents.UserLoginFailed, userId, metadata));

    private async Task<Result<Unit>> FailAsync(SecurityCounterWrite write, Guid userId, string reason, Error error, CancellationToken ct)
    {
        await counters.WriteAsync(write, ct).ConfigureAwait(false);
        AuthenticationLog.CredentialFailed(_logger, Flow, reason, userId);
        return error;
    }
}
