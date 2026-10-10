using YourPOS.Application.Authorization;
using YourPOS.Application.Validation;

namespace YourPOS.Application.Identity.Users;

/// <summary>Unknown permission codes are a validation error on <c>Permissions</c>; Owner-reserved codes are a business rule in the handler.</summary>
internal sealed class UpdateRolePermissionsValidator : IValidator<UpdateRolePermissionsCommand>
{
    public void Validate(UpdateRolePermissionsCommand instance, ValidationErrors errors)
    {
        UserManagementValidation.CheckId(instance.RoleId, nameof(UpdateRolePermissionsCommand.RoleId), IdentityErrorCodes.RoleNotFound, errors);
        if (instance.Permissions is null || instance.Permissions.Any(code => code is null || !PermissionCatalog.IsKnown(code)))
        {
            errors.Add(nameof(UpdateRolePermissionsCommand.Permissions), IdentityErrorCodes.UnknownPermission);
        }
    }
}
