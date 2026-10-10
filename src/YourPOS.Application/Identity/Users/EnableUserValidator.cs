using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Users;

internal sealed class EnableUserValidator : IValidator<EnableUserCommand>
{
    public void Validate(EnableUserCommand instance, ValidationErrors errors)
        => UserManagementValidation.CheckId(instance.UserId, nameof(EnableUserCommand.UserId), IdentityErrorCodes.UserNotFound, errors);
}
