using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Users;

internal sealed class UnlockUserValidator : IValidator<UnlockUserCommand>
{
    public void Validate(UnlockUserCommand instance, ValidationErrors errors)
        => UserManagementValidation.CheckId(instance.UserId, nameof(UnlockUserCommand.UserId), IdentityErrorCodes.UserNotFound, errors);
}
