using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Domain.Common;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;
using Reasons = YourPOS.Application.Identity.IdentityAuditEvents.Reasons;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Issues a one-time grant (SECURITY.md §6.5, D-A3): a step-up when the approver is the current user, otherwise a
/// manager override (override-eligible permissions only). The approver must be active and hold the permission through
/// their stored role (not a session snapshot). Failures count against the APPROVER's lockout counter and write
/// <c>override.denied</c> through ISecurityCounterWriter (R4, D-A8); success saves <c>override.granted</c> (plus the
/// approver's rehash/counter reset) and only then adds the grant (D-A1).
/// </summary>
internal sealed class RequestOverrideHandler(
    IUserRepository users,
    IRoleRepository roles,
    IPasswordHasher hasher,
    ISecurityCounterWriter counters,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    UserSessionContext session,
    IOverrideGrantStore grants,
    IClock clock,
    ILoggerFactory loggerFactory) : ICommandHandler<RequestOverrideCommand, OverrideGrantIssued>
{
    private const string Flow = "override";
    private readonly ILogger _logger = loggerFactory.CreateLogger(AuthenticationLog.Category);

    public async Task<Result<OverrideGrantIssued>> HandleAsync(RequestOverrideCommand command, CancellationToken ct)
    {
        if (session.Session is not { } current)
        {
            return Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated);
        }

        var password = PasswordPolicy.Normalize(command.ApproverPassword.Reveal());
        var username = Username.Create(command.ApproverUsername);
        var isStepUp = username.IsSuccess && string.Equals(username.Value.Value, current.Username, StringComparison.OrdinalIgnoreCase);
        var kind = isStepUp ? OverrideGrantKind.StepUp : OverrideGrantKind.Override;
        var metadata = Metadata(
            ("permission", command.Permission),
            ("requestName", command.RequestName),
            ("kind", isStepUp ? "step_up" : "override"));

        if (!isStepUp && !PermissionCatalog.IsOverrideEligible(command.Permission))
        {
            // Decided before any lookup or verification: the answer does not depend on the approver (no oracle, no count).
            metadata["reason"] = Reasons.NotOverrideEligible;
            return await FailAsync(AuditOnly(SecurityCounterKinds.FailedLogin, null, Denied(null, metadata)), null,
                Reasons.NotOverrideEligible, BusinessRule(IdentityErrorCodes.OverrideNotAllowed), ct).ConfigureAwait(false);
        }

        var approver = username.IsSuccess ? await users.FindByUsernameAsync(username.Value, ct).ConfigureAwait(false) : null;
        var now = clock.UtcNow;
        if (approver is null)
        {
            await hasher.PerformDummyVerificationAsync(password, ct).ConfigureAwait(false);
            metadata["reason"] = Reasons.UnknownUser;
            return await FailAsync(AuditOnly(SecurityCounterKinds.FailedLogin, null, Denied(null, metadata)), null,
                Reasons.UnknownUser, BusinessRule(IdentityErrorCodes.OverrideInvalidCredentials), ct).ConfigureAwait(false);
        }

        metadata["approverUsername"] = approver.Username.Value;
        if (LockoutPolicy.IsLocked(approver.LockedUntil, now))
        {
            metadata["reason"] = Reasons.LockedOut;
            return await FailAsync(AuditOnly(SecurityCounterKinds.FailedLogin, approver.Id, Denied(approver.Id, metadata)), approver.Id,
                Reasons.LockedOut, Locked(IdentityErrorCodes.AccountLocked, approver.LockedUntil!.Value), ct).ConfigureAwait(false);
        }

        var verification = await hasher.VerifyAsync(password, approver.PasswordHash, ct).ConfigureAwait(false);
        if (verification == PasswordVerificationResult.UnsupportedFormat)
        {
            AuthenticationLog.UnsupportedHashFormat(_logger, "user", approver.Id);
            metadata["reason"] = Reasons.UnsupportedHashFormat;
            return await FailAsync(AuditOnly(SecurityCounterKinds.FailedLogin, approver.Id, Denied(approver.Id, metadata)), approver.Id,
                Reasons.UnsupportedHashFormat, BusinessRule(IdentityErrorCodes.OverrideInvalidCredentials), ct).ConfigureAwait(false);
        }

        if (!IsVerified(verification))
        {
            metadata["reason"] = Reasons.InvalidPassword;
            var write = UserFailure(approver, now, IdentityAuditEvents.OverrideDenied, metadata, approverUserId: approver.Id);
            if (write.Values?.LockedUntil is { } until)
            {
                AuthenticationLog.LockoutStarted(_logger, "user", approver.Id, until);
            }

            return await FailAsync(write, approver.Id, Reasons.InvalidPassword, BusinessRule(IdentityErrorCodes.OverrideInvalidCredentials), ct).ConfigureAwait(false);
        }

        if (!approver.IsActive)
        {
            metadata["reason"] = Reasons.AccountDisabled;
            return await FailAsync(AuditOnly(SecurityCounterKinds.FailedLogin, approver.Id, Denied(approver.Id, metadata)), approver.Id,
                Reasons.AccountDisabled, BusinessRule(IdentityErrorCodes.AccountDisabled), ct).ConfigureAwait(false);
        }

        var approverPermissions = IdentityRules.EffectivePermissions(
            approver.RoleId, await roles.GetPermissionCodesAsync(approver.RoleId, ct).ConfigureAwait(false));
        if (!approverPermissions.Contains(command.Permission))
        {
            metadata["reason"] = Reasons.ApproverNotAuthorized;
            return await FailAsync(AuditOnly(SecurityCounterKinds.FailedLogin, approver.Id, Denied(approver.Id, metadata)), approver.Id,
                Reasons.ApproverNotAuthorized, BusinessRule(IdentityErrorCodes.OverrideApproverNotAuthorized), ct).ConfigureAwait(false);
        }

        await ApplyVerifiedAsync(approver, password, verification, hasher, now, ct).ConfigureAwait(false);
        var grant = new OverrideGrant(
            Guid.CreateVersion7(), kind, command.Permission, command.RequestName, current.UserId, approver.Id, now + OverrideGrant.Lifetime);
        metadata["grantId"] = grant.GrantId;
        audit.Stage(UserAudit(IdentityAuditEvents.OverrideGranted, approver.Id, metadata) with { ApproverUserId = approver.Id });
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

        grants.Add(grant);
        return Result.Success(new OverrideGrantIssued(grant.GrantId, grant.Kind, grant.ExpiresAt));
    }

    private static AuditEntry Denied(Guid? approverId, Dictionary<string, object?> metadata)
        => UserAudit(IdentityAuditEvents.OverrideDenied, approverId, metadata) with { ApproverUserId = approverId };

    private async Task<Result<OverrideGrantIssued>> FailAsync(SecurityCounterWrite write, Guid? approverId, string reason, Error error, CancellationToken ct)
    {
        await counters.WriteAsync(write, ct).ConfigureAwait(false);
        AuthenticationLog.CredentialFailed(_logger, Flow, reason, approverId);
        return error;
    }
}
