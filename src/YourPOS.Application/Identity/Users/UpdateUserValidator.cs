using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Users;

internal sealed class UpdateUserValidator : IValidator<UpdateUserCommand>
{
    public void Validate(UpdateUserCommand instance, ValidationErrors errors)
    {
        UserManagementValidation.CheckId(instance.UserId, nameof(UpdateUserCommand.UserId), IdentityErrorCodes.UserNotFound, errors);
        UserManagementValidation.CheckProfile(instance.DisplayName, instance.RoleId, instance.PreferredLanguage, errors,
            nameof(UpdateUserCommand.DisplayName), nameof(UpdateUserCommand.RoleId), nameof(UpdateUserCommand.PreferredLanguage));
    }
}
