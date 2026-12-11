using YourPOS.Application.Validation;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Structural checks only: an empty field is not an attempt (nothing counted). A malformed username is NOT rejected
/// here — the handler treats it as an unknown user (dummy verification, generic answer; D-A6).
/// </summary>
internal sealed class LoginValidator : IValidator<LoginCommand>
{
    public void Validate(LoginCommand instance, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(instance.Username))
        {
            errors.Add(nameof(LoginCommand.Username), IdentityErrorCodes.InvalidUsername);
        }

        if (instance.Password is null || instance.Password.IsEmpty || instance.Password.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(LoginCommand.Password), IdentityErrorCodes.InvalidCredentials);
        }
    }
}
