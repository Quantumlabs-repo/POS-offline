using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Users;

internal sealed class GetUserValidator : IValidator<GetUserQuery>
{
    public void Validate(GetUserQuery instance, ValidationErrors errors)
        => UserManagementValidation.CheckId(instance.UserId, nameof(GetUserQuery.UserId), IdentityErrorCodes.UserNotFound, errors);
}
