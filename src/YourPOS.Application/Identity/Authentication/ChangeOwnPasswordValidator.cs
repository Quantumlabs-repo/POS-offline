using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Validation;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Structural checks: current password present, new password present and different from the current one (after NFC).
/// The full policy (blocklist, username, store name) runs in the handler.
/// </summary>
internal sealed class ChangeOwnPasswordValidator : IValidator<ChangeOwnPasswordCommand>
{
    public void Validate(ChangeOwnPasswordCommand instance, ValidationErrors errors)
    {
        if (instance.CurrentPassword is null || instance.CurrentPassword.IsEmpty || instance.CurrentPassword.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(ChangeOwnPasswordCommand.CurrentPassword), IdentityErrorCodes.CurrentPasswordIncorrect);
        }

        if (instance.NewPassword is null || instance.NewPassword.IsEmpty)
        {
            errors.Add(nameof(ChangeOwnPasswordCommand.NewPassword), IdentityErrorCodes.PasswordTooShort);
            return;
        }

        if (instance.NewPassword.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(ChangeOwnPasswordCommand.NewPassword), IdentityErrorCodes.PasswordTooLong);
            return;
        }

        if (instance.CurrentPassword is { IsEmpty: false }
            && string.Equals(
                PasswordPolicy.Normalize(instance.CurrentPassword.Reveal()),
                PasswordPolicy.Normalize(instance.NewPassword.Reveal()),
                StringComparison.Ordinal))
        {
            errors.Add(nameof(ChangeOwnPasswordCommand.NewPassword), IdentityErrorCodes.PasswordSameAsCurrent);
        }
    }
}
