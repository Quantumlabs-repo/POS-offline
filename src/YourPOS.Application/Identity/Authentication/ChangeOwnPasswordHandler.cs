using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;
using Reasons = YourPOS.Application.Identity.IdentityAuditEvents.Reasons;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// The signed-in user replaces their password (SECURITY.md §5.3; also the forced change after a temporary password):
/// current password verified, new password checked against the policy (own username, store name), hashed, saved with
/// <c>must_change_password = false</c> and audited <c>user.password_changed</c> {forced}; then the session's
/// must-change flag is cleared (D-A1). A wrong current password is a [CommitsOnFailure] failure: it counts against the account's lockout and is audited
/// <c>user.login_failed</c> {flow: change_password}; a locked account is refused before any hashing.
/// </summary>
internal sealed class ChangeOwnPasswordHandler(
    IUserRepository users,
    IPasswordHasher hasher,
    IBusinessSettingsStore settings,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    ISecurityCounterWriter counters,
    UserSessionContext session,
    IClock clock,
    ILoggerFactory loggerFactory) : ICommandHandler<ChangeOwnPasswordCommand, Unit>
{
    private readonly ILogger _logger = loggerFactory.CreateLogger(AuthenticationLog.Category);

    public async Task<Result<Unit>> HandleAsync(ChangeOwnPasswordCommand command, CancellationToken ct)
    {
        if (session.Session is not { } current)
        {
            return Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated);
        }

        if (await users.GetAsync(current.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserNotFound();
        }

        var now = clock.UtcNow;
        if (LockoutPolicy.IsLocked(user.LockedUntil, now))
        {
            return Locked(IdentityErrorCodes.AccountLocked, user.LockedUntil!.Value);
        }

        var store = await settings.GetStoreAsync(ct).ConfigureAwait(false);
        var violations = PasswordPolicy.Check(command.NewPassword.Reveal(), user.Username.Value, store.Name);
        if (violations.Count != 0)
        {
            return FieldError(nameof(ChangeOwnPasswordCommand.NewPassword), violations);
        }

        var verification = await hasher.VerifyAsync(PasswordPolicy.Normalize(command.CurrentPassword.Reveal()), user.PasswordHash, ct).ConfigureAwait(false);
        if (verification == PasswordVerificationResult.UnsupportedFormat)
        {
            AuthenticationLog.UnsupportedHashFormat(_logger, "user", user.Id);
        }

        if (!IsVerified(verification))
        {
            // Counted like any other credential check (SECURITY.md §5.4): this command must not be a free password oracle.
            var metadata = Metadata(("flow", "change_password"), ("reason", Reasons.InvalidPassword));
            var write = UserFailure(user, now, IdentityAuditEvents.UserLoginFailed, metadata);
            await counters.WriteAsync(write, ct).ConfigureAwait(false);
            AuthenticationLog.CredentialFailed(_logger, "change_password", Reasons.InvalidPassword, user.Id);
            return BusinessRule(IdentityErrorCodes.CurrentPasswordIncorrect);
        }

        var forced = user.MustChangePassword;
        var hash = await hasher.HashAsync(PasswordPolicy.Normalize(command.NewPassword.Reveal()), ct).ConfigureAwait(false);
        user.ChangePasswordHash(hash, mustChangePassword: false, clock.UtcNow);
        audit.Stage(UserAudit(IdentityAuditEvents.UserPasswordChanged, user.Id, Metadata(("forced", forced))));
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

        session.ClearMustChangePassword();
        return Result.Success(Unit.Value);
    }
}
