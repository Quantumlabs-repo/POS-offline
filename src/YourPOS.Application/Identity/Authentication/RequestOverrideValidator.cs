using System.Text.RegularExpressions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Validation;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Structural checks: a catalog permission code, a request type name shaped like a command/query name
/// (<c>^[A-Z][A-Za-z0-9]{0,99}(Command|Query)$</c>), an approver username and password present. Empty fields are not
/// attempts (nothing counted).
/// </summary>
internal sealed partial class RequestOverrideValidator : IValidator<RequestOverrideCommand>
{
    public void Validate(RequestOverrideCommand instance, ValidationErrors errors)
    {
        if (instance.Permission is null || !PermissionCatalog.IsKnown(instance.Permission))
        {
            errors.Add(nameof(RequestOverrideCommand.Permission), IdentityErrorCodes.InvalidOverrideRequest);
        }

        if (instance.RequestName is null || !RequestNamePattern().IsMatch(instance.RequestName))
        {
            errors.Add(nameof(RequestOverrideCommand.RequestName), IdentityErrorCodes.InvalidOverrideRequest);
        }

        if (string.IsNullOrWhiteSpace(instance.ApproverUsername))
        {
            errors.Add(nameof(RequestOverrideCommand.ApproverUsername), IdentityErrorCodes.OverrideInvalidCredentials);
        }

        if (instance.ApproverPassword is null || instance.ApproverPassword.IsEmpty || instance.ApproverPassword.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(RequestOverrideCommand.ApproverPassword), IdentityErrorCodes.OverrideInvalidCredentials);
        }
    }

    [GeneratedRegex("^[A-Z][A-Za-z0-9]{0,99}(Command|Query)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RequestNamePattern();
}
