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
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;
using Reasons = YourPOS.Application.Identity.IdentityAuditEvents.Reasons;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Signs in (SECURITY.md §5.4, §6.1, §6.4; D-A1, D-A6, D-A7). Failures commit only through ISecurityCounterWriter
/// (R4) and always look alike to the caller for unknown users and wrong passwords. Success saves the bookkeeping and the
/// audit rows once, then (switch user) ends the previous session, drops its grants and begins the new session.
/// </summary>
internal sealed class LoginHandler(
    IUserRepository users,
    IRoleRepository roles,
    IPasswordHasher hasher,
    IBusinessSettingsStore settings,
    ISecurityCounterWriter counters,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    UserSessionContext session,
    IOverrideGrantStore grants,
    IClock clock,
    ILoggerFactory loggerFactory) : ICommandHandler<LoginCommand, LoginResult>
{
    private const string Flow = "login";
    private readonly ILogger _logger = loggerFactory.CreateLogger(AuthenticationLog.Category);

    public async Task<Result<LoginResult>> HandleAsync(LoginCommand command, CancellationToken ct)
    {
        var password = PasswordPolicy.Normalize(command.Password.Reveal());
        var username = Username.Create(command.Username);
        var user = username.IsSuccess ? await users.FindByUsernameAsync(username.Value, ct).ConfigureAwait(false) : null;
        var now = clock.UtcNow;

        if (user is null)
        {
            // Same cost as a real verification; the typed text is never recorded (SECURITY.md §13.1).
            await hasher.PerformDummyVerificationAsync(password, ct).ConfigureAwait(false);
            return await FailAsync(
                AuditOnly(SecurityCounterKinds.FailedLogin, null, UserAudit(IdentityAuditEvents.UserLoginFailed, null, Metadata(("reason", Reasons.UnknownUser)))),
                null, Reasons.UnknownUser, BusinessRule(IdentityErrorCodes.InvalidCredentials), ct).ConfigureAwait(false);
        }

        var known = Metadata(("username", user.Username.Value));
        if (LockoutPolicy.IsLocked(user.LockedUntil, now))
        {
            known["reason"] = Reasons.LockedOut;
            // Timing parity with the unknown-user path (the locked message itself is a documented product decision, SECURITY §5.4).
            await hasher.PerformDummyVerificationAsync(password, ct).ConfigureAwait(false);
            return await FailAsync(
                AuditOnly(SecurityCounterKinds.FailedLogin, user.Id, UserAudit(IdentityAuditEvents.UserLoginFailed, user.Id, known)),
                user.Id, Reasons.LockedOut, Locked(IdentityErrorCodes.AccountLocked, user.LockedUntil!.Value), ct).ConfigureAwait(false);
        }

        var verification = await hasher.VerifyAsync(password, user.PasswordHash, ct).ConfigureAwait(false);
        if (verification == PasswordVerificationResult.UnsupportedFormat)
        {
            AuthenticationLog.UnsupportedHashFormat(_logger, "user", user.Id);
            known["reason"] = Reasons.UnsupportedHashFormat;
            return await FailAsync(
                AuditOnly(SecurityCounterKinds.FailedLogin, user.Id, UserAudit(IdentityAuditEvents.UserLoginFailed, user.Id, known)),
                user.Id, Reasons.UnsupportedHashFormat, BusinessRule(IdentityErrorCodes.InvalidCredentials), ct).ConfigureAwait(false);
        }

        if (!IsVerified(verification))
        {
            known["reason"] = Reasons.InvalidPassword;
            var write = UserFailure(user, now, IdentityAuditEvents.UserLoginFailed, known);
            if (write.Values?.LockedUntil is { } until)
            {
                AuthenticationLog.LockoutStarted(_logger, "user", user.Id, until);
            }

            return await FailAsync(write, user.Id, Reasons.InvalidPassword, BusinessRule(IdentityErrorCodes.InvalidCredentials), ct).ConfigureAwait(false);
        }

        if (!user.IsActive)
        {
            known["reason"] = Reasons.AccountDisabled;
            return await FailAsync(
                AuditOnly(SecurityCounterKinds.FailedLogin, user.Id, UserAudit(IdentityAuditEvents.UserLoginFailed, user.Id, known)),
                user.Id, Reasons.AccountDisabled, BusinessRule(IdentityErrorCodes.AccountDisabled), ct).ConfigureAwait(false);
        }

        await ApplyVerifiedAsync(user, password, verification, hasher, now, ct).ConfigureAwait(false);

        var permissions = IdentityRules.EffectivePermissions(user.RoleId, await roles.GetPermissionCodesAsync(user.RoleId, ct).ConfigureAwait(false));
        var store = await settings.GetStoreAsync(ct).ConfigureAwait(false);
        var security = await settings.GetSecurityAsync(ct).ConfigureAwait(false);
        var sessionId = Guid.CreateVersion7();

        var previous = session.Session;
        if (previous is not null)
        {
            audit.Stage(UserAudit(IdentityAuditEvents.UserLoggedOut, previous.UserId, Metadata(("reason", Reasons.SwitchUser)))
                with { ActorUserId = previous.UserId, ActorSessionId = previous.SessionId });
        }

        audit.Stage(UserAudit(IdentityAuditEvents.UserLoggedIn, user.Id, Metadata(("sessionId", sessionId)))
            with { ActorUserId = user.Id, ActorSessionId = sessionId });

        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

        // Only after the commit (D-A1): a failed save never leaves a session without its audit rows.
        if (previous is not null)
        {
            session.EndSession();
            grants.Clear();
        }

        session.BeginSession(
            new UserSession(sessionId, user.Id, user.Username.Value, permissions)
            {
                DisplayName = user.DisplayName,
                RoleId = user.RoleId,
                AuthenticatedAtUtc = now,
            },
            user.MustChangePassword,
            user.PreferredLanguage);
        AuthenticationLog.SignedIn(_logger, user.Id, sessionId);

        return Result.Success(new LoginResult(
            sessionId,
            user.Id,
            user.Username.Value,
            user.DisplayName,
            user.RoleId,
            permissions,
            user.PreferredLanguage ?? store.DefaultUiLanguage,
            user.MustChangePassword,
            security.IdleLockMinutes));
    }

    private async Task<Result<LoginResult>> FailAsync(SecurityCounterWrite write, Guid? userId, string reason, Error error, CancellationToken ct)
    {
        await counters.WriteAsync(write, ct).ConfigureAwait(false);
        AuthenticationLog.CredentialFailed(_logger, Flow, reason, userId);
        return error;
    }
}
