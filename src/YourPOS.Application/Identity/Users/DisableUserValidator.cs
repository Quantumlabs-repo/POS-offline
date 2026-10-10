using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Users;

internal sealed class DisableUserValidator : IValidator<DisableUserCommand>
{
    public void Validate(DisableUserCommand instance, ValidationErrors errors)
        => UserManagementValidation.CheckId(instance.UserId, nameof(DisableUserCommand.UserId), IdentityErrorCodes.UserNotFound, errors);
}
