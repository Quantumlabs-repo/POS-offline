using YourPOS.Application.Validation;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Structural checks: username, recovery code and new password present. A non-empty malformed code is NOT rejected
/// here: it is a wrong code and is counted by the handler (D-A6).
/// </summary>
internal sealed class RecoverOwnerPasswordValidator : IValidator<RecoverOwnerPasswordCommand>
{
    public void Validate(RecoverOwnerPasswordCommand instance, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(instance.Username))
        {
            errors.Add(nameof(RecoverOwnerPasswordCommand.Username), IdentityErrorCodes.InvalidUsername);
        }

        if (instance.RecoveryCode is null || instance.RecoveryCode.IsBlank || instance.RecoveryCode.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(RecoverOwnerPasswordCommand.RecoveryCode), IdentityErrorCodes.RecoveryCodeInvalid);
        }

        if (instance.NewPassword is null || instance.NewPassword.IsEmpty)
        {
            errors.Add(nameof(RecoverOwnerPasswordCommand.NewPassword), IdentityErrorCodes.PasswordTooShort);
        }
        else if (instance.NewPassword.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(RecoverOwnerPasswordCommand.NewPassword), IdentityErrorCodes.PasswordTooLong);
        }
    }
}
