using YourPOS.Application.Validation;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>An empty or absurdly long password is not an attempt (nothing counted).</summary>
internal sealed class UnlockSessionValidator : IValidator<UnlockSessionCommand>
{
    public void Validate(UnlockSessionCommand instance, ValidationErrors errors)
    {
        if (instance.Password is null || instance.Password.IsEmpty || instance.Password.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(UnlockSessionCommand.Password), IdentityErrorCodes.InvalidCredentials);
        }
    }
}
