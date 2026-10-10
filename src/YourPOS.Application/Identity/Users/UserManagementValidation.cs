using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Security;
using YourPOS.Application.Validation;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Users;

/// <summary>Field checks shared by the user-management validators (structural only; rules live in the handlers).</summary>
internal static class UserManagementValidation
{
    public static void CheckId(Guid id, string field, string code, ValidationErrors errors)
    {
        if (id == Guid.Empty)
        {
            errors.Add(field, code);
        }
    }

    public static void CheckProfile(
        string? displayName, Guid roleId, string? preferredLanguage, ValidationErrors errors,
        string displayNameField, string roleField, string languageField)
    {
        if (!IdentityRules.IsValidDisplayName(displayName))
        {
            errors.Add(displayNameField, IdentityErrorCodes.InvalidDisplayName);
        }

        CheckId(roleId, roleField, IdentityErrorCodes.RoleNotFound, errors);
        if (!IdentityRules.IsValidPreferredLanguage(preferredLanguage))
        {
            errors.Add(languageField, IdentityErrorCodes.UnsupportedLanguage);
        }
    }

    public static void CheckPassword(SecretText? password, string field, ValidationErrors errors)
    {
        if (password is null || password.IsEmpty)
        {
            errors.Add(field, IdentityErrorCodes.PasswordTooShort);
        }
        else if (password.Length > MaximumSecretInputLength)
        {
            errors.Add(field, IdentityErrorCodes.PasswordTooLong);
        }
    }
}
