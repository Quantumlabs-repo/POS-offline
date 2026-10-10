using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Authentication;

/// <summary><c>en</c>, <c>ar</c> or null (store default).</summary>
internal sealed class ChangeOwnLanguageValidator : IValidator<ChangeOwnLanguageCommand>
{
    public void Validate(ChangeOwnLanguageCommand instance, ValidationErrors errors)
    {
        if (!IdentityRules.IsValidPreferredLanguage(instance.Language))
        {
            errors.Add(nameof(ChangeOwnLanguageCommand.Language), IdentityErrorCodes.UnsupportedLanguage);
        }
    }
}
