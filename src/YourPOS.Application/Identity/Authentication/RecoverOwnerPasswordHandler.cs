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
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;
using Reasons = YourPOS.Application.Identity.IdentityAuditEvents.Reasons;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// "Forgot Owner password" (SECURITY.md §5.5, D-A6/D-A7). Order: new-password policy (so a validation answer never
/// reveals whether the code is right) → configured → global recovery lockout → code verification (a malformed code is a
/// wrong code: dummy verification, counted) → the target must be an active Owner (code not consumed) → success: new
/// password (no forced change), the Owner's lockout cleared, a new code staged (single use), <c>recovery_code.used</c>
/// saved. Failures commit the global counter and <c>recovery_code.use_failed</c> through ISecurityCounterWriter (R4).
/// </summary>
internal sealed class RecoverOwnerPasswordHandler(
    IOwnerRecoveryStore recovery,
    IUserRepository users,
    IPasswordHasher hasher,
    IBusinessSettingsStore settings,
    ISecurityCounterWriter counters,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILoggerFactory loggerFactory) : ICommandHandler<RecoverOwnerPasswordCommand, OwnerPasswordRecovered>
{
    private const string Flow = "recovery";
    private readonly ILogger _logger = loggerFactory.CreateLogger(AuthenticationLog.Category);

    public async Task<Result<OwnerPasswordRecovered>> HandleAsync(RecoverOwnerPasswordCommand command, CancellationToken ct)
    {
        var store = await settings.GetStoreAsync(ct).ConfigureAwait(false);
        var violations = PasswordPolicy.Check(command.NewPassword.Reveal(), command.Username?.Trim(), store.Name);
        if (violations.Count != 0)
        {
            return FieldError(nameof(RecoverOwnerPasswordCommand.NewPassword), violations);
        }

        if (await recovery.GetAsync(ct).ConfigureAwait(false) is not { } state)
        {
            return BusinessRule(IdentityErrorCodes.RecoveryNotConfigured);
        }

        var now = clock.UtcNow;
        if (LockoutPolicy.IsLocked(state.LockedUntil, now))
        {
            return await FailAsync(AuditOnly(Metadata(("reason", Reasons.LockedOut))), Reasons.LockedOut,
                Locked(IdentityErrorCodes.RecoveryLocked, state.LockedUntil!.Value), ct).ConfigureAwait(false);
        }

        var code = OwnerRecoveryCode.Normalize(command.RecoveryCode.Reveal());
        PasswordVerificationResult verification;
        if (code is null)
        {
            await hasher.PerformDummyVerificationAsync(command.RecoveryCode.Reveal(), ct).ConfigureAwait(false);
            verification = PasswordVerificationResult.Failed;
        }
        else
        {
            verification = await hasher.VerifyAsync(code, state.CodeHash, ct).ConfigureAwait(false);
        }

        if (verification == PasswordVerificationResult.UnsupportedFormat)
        {
            AuthenticationLog.UnsupportedHashFormat(_logger, "owner_recovery", null);
            return await FailAsync(AuditOnly(Metadata(("reason", Reasons.UnsupportedHashFormat))), Reasons.UnsupportedHashFormat,
                BusinessRule(IdentityErrorCodes.RecoveryCodeInvalid), ct).ConfigureAwait(false);
        }

        if (!IsVerified(verification))
        {
            var failedCount = state.FailedAttemptCount + 1;
            var lockedUntil = LockoutPolicy.LockedUntilAfter(failedCount, now);
            var metadata = Metadata(("reason", Reasons.InvalidCode), ("failedCount", failedCount));
            if (lockedUntil is { } until)
            {
                metadata["lockedUntil"] = until;
                AuthenticationLog.LockoutStarted(_logger, "owner_recovery", null, until);
            }

            var write = AuditOnly(metadata) with { Values = new SecurityCounterValues(failedCount, lockedUntil, now) };
            return await FailAsync(write, Reasons.InvalidCode, BusinessRule(IdentityErrorCodes.RecoveryCodeInvalid), ct).ConfigureAwait(false);
        }

        var username = Username.Create(command.Username);
        var owner = username.IsSuccess ? await users.FindByUsernameAsync(username.Value, ct).ConfigureAwait(false) : null;
        if (owner is not { IsActive: true } || owner.RoleId != SystemRoles.OwnerId)
        {
            // The code was right: not counted and not consumed. The typed username is recorded only when it exists.
            var metadata = Metadata(("reason", Reasons.InvalidTarget));
            if (owner is not null)
            {
                metadata["username"] = owner.Username.Value;
                metadata["targetUserId"] = owner.Id;
            }

            return await FailAsync(AuditOnly(metadata), Reasons.InvalidTarget, BusinessRule(IdentityErrorCodes.RecoveryTargetInvalid), ct).ConfigureAwait(false);
        }

        var passwordHash = await hasher.HashAsync(PasswordPolicy.Normalize(command.NewPassword.Reveal()), ct).ConfigureAwait(false);
        owner.ChangePasswordHash(passwordHash, mustChangePassword: false, now);
        owner.ClearFailedLogins(now);

        var newCode = OwnerRecoveryCode.Generate();
        var newCodeHash = await hasher.HashAsync(OwnerRecoveryCode.Normalize(newCode)!, ct).ConfigureAwait(false);
        await recovery.SetCodeAsync(newCodeHash, now, ct).ConfigureAwait(false);

        audit.Stage(UserAudit(IdentityAuditEvents.RecoveryCodeUsed, owner.Id, Metadata(("username", owner.Username.Value))));
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(new OwnerPasswordRecovered(owner.Id, new SecretText(newCode)));
    }

    private static SecurityCounterWrite AuditOnly(Dictionary<string, object?> metadata)
        => AuthenticationSupport.AuditOnly(SecurityCounterKinds.FailedRecovery, null, UserAudit(IdentityAuditEvents.RecoveryCodeUseFailed, null, metadata));

    private async Task<Result<OwnerPasswordRecovered>> FailAsync(SecurityCounterWrite write, string reason, Error error, CancellationToken ct)
    {
        await counters.WriteAsync(write, ct).ConfigureAwait(false);
        AuthenticationLog.CredentialFailed(_logger, Flow, reason, null);
        return error;
    }
}
