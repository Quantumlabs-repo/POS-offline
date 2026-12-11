using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Identity.Users;

/// <summary>
/// Creates a user (SECURITY.md §7.3): the role must exist and be assignable by the actor (Manager hierarchy rule), the
/// username must be unused (case-insensitive), the temporary password must satisfy the policy; the account must change
/// its password at first login (D-A10). Audited <c>user.created</c>.
/// </summary>
internal sealed class CreateUserHandler(
    IUserRepository users,
    IRoleRepository roles,
    IPasswordHasher hasher,
    IBusinessSettingsStore settings,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<CreateUserCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(CreateUserCommand command, CancellationToken ct)
    {
        var username = Username.Parse(command.Username);
        if (await roles.GetAsync(command.RoleId, ct).ConfigureAwait(false) is null)
        {
            return UserManagementSupport.RoleNotFound();
        }

        if (!IdentityRules.CanAssignRole(currentUser.RoleId, command.RoleId))
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.HierarchyViolation);
        }

        if (await users.UsernameExistsAsync(username, null, ct).ConfigureAwait(false))
        {
            return Error.Create(ErrorCategory.Conflict, IdentityErrorCodes.DuplicateUsername);
        }

        if (await UserManagementSupport.CheckTemporaryPasswordAsync(
                command.TemporaryPassword, username.Value, nameof(CreateUserCommand.TemporaryPassword), settings, ct)
            .ConfigureAwait(false) is { } passwordError)
        {
            return passwordError;
        }

        var hash = await hasher.HashAsync(PasswordPolicy.Normalize(command.TemporaryPassword.Reveal()), ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        var user = User.Create(username, command.DisplayName, hash, command.RoleId, command.PreferredLanguage, now);
        user.ChangePasswordHash(hash, mustChangePassword: true, now);
        users.Add(user);

        audit.Stage(UserManagementSupport.UserAudit(IdentityAuditEvents.UserCreated, user.Id, new(StringComparer.Ordinal)
        {
            ["username"] = user.Username.Value,
            ["roleId"] = user.RoleId,
        }));
        return Result.Success(user.Id);
    }
}
