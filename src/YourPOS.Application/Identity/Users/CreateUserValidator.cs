using YourPOS.Application.Validation;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Identity.Users;

/// <summary>Structural checks; the password policy (blocklist, username, store name) runs in the handler.</summary>
internal sealed class CreateUserValidator : IValidator<CreateUserCommand>
{
    public void Validate(CreateUserCommand instance, ValidationErrors errors)
    {
        if (Username.Create(instance.Username).IsFailure)
        {
            errors.Add(nameof(CreateUserCommand.Username), IdentityErrorCodes.InvalidUsername);
        }

        UserManagementValidation.CheckProfile(instance.DisplayName, instance.RoleId, instance.PreferredLanguage, errors,
            nameof(CreateUserCommand.DisplayName), nameof(CreateUserCommand.RoleId), nameof(CreateUserCommand.PreferredLanguage));
        UserManagementValidation.CheckPassword(instance.TemporaryPassword, nameof(CreateUserCommand.TemporaryPassword), errors);
    }
}
