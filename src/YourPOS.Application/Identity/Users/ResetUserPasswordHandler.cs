using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Users;

/// <summary>
/// Sets an admin-chosen temporary password on another account (SECURITY.md §7.3, D-A10): not oneself, Manager hierarchy
/// rule, password policy with the target's username; the user must change it at the next login and the account's
/// failed-attempt counter and lockout are cleared. Audited <c>user.password_reset</c> (never the password or hash).
/// </summary>
internal sealed class ResetUserPasswordHandler(
    IUserRepository users,
    IPasswordHasher hasher,
    IBusinessSettingsStore settings,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<ResetUserPasswordCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ResetUserPasswordCommand command, CancellationToken ct)
    {
        if (await users.GetAsync(command.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserManagementSupport.UserNotFound();
        }

        if (UserManagementSupport.CheckCanManageOther(currentUser, user) is { } error)
        {
            return error;
        }

        if (await UserManagementSupport.CheckTemporaryPasswordAsync(
                command.TemporaryPassword, user.Username.Value, nameof(ResetUserPasswordCommand.TemporaryPassword), settings, ct)
            .ConfigureAwait(false) is { } passwordError)
        {
            return passwordError;
        }

        var hash = await hasher.HashAsync(PasswordPolicy.Normalize(command.TemporaryPassword.Reveal()), ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        user.ChangePasswordHash(hash, mustChangePassword: true, now);
        user.ClearFailedLogins(now);
        audit.Stage(UserManagementSupport.UserAudit(IdentityAuditEvents.UserPasswordReset, user.Id));
        return Result.Success(Unit.Value);
    }
}
