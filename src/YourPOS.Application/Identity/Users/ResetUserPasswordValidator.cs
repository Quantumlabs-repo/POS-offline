using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Users;

internal sealed class ResetUserPasswordValidator : IValidator<ResetUserPasswordCommand>
{
    public void Validate(ResetUserPasswordCommand instance, ValidationErrors errors)
    {
        UserManagementValidation.CheckId(instance.UserId, nameof(ResetUserPasswordCommand.UserId), IdentityErrorCodes.UserNotFound, errors);
        UserManagementValidation.CheckPassword(instance.TemporaryPassword, nameof(ResetUserPasswordCommand.TemporaryPassword), errors);
    }
}
