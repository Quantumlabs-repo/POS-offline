using YourPOS.Application.Authorization;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// Step-up and override contracts (SECURITY.md §6.5, Phase 4 decisions D-A3/D-A4/D-A5) over every command in the src
/// assemblies.
/// </summary>
public sealed class GrantContractTests
{
    /// <summary>
    /// The Identity commands that require step-up (SECURITY.md §6.5 table: create/disable/enable user, change role,
    /// reset another user's password, change role permission sets, regenerate the recovery code). UnlockUserCommand is
    /// deliberately absent. Later phases add theirs (restore, license, settings, export, cost correction, cache rebuild).
    /// </summary>
    private static readonly string[] IdentityStepUpCommands =
    [
        "CreateUserCommand", "UpdateUserCommand", "DisableUserCommand", "EnableUserCommand", "ResetUserPasswordCommand",
        "UpdateRolePermissionsCommand", "RegenerateRecoveryCodeCommand",
    ];

    private static readonly IReadOnlyCollection<Type> Commands =
        [.. TypeCollections.From(SourceAssemblies.UseCaseAssemblies).Where(UseCaseContracts.IsCommand)];

    [Fact]
    public void StepUpCommands_AreGrantBearersWithAPermission()
        => Commands
            .Where(type => type.IsDefined(typeof(RequiresStepUpAttribute), inherit: false))
            .Where(type => !typeof(IGrantBearer).IsAssignableFrom(type) || !type.IsDefined(typeof(RequiresPermissionAttribute), inherit: false))
            .Select(type => type.FullName)
            .ShouldBeEmpty();

    [Fact]
    public void OverrideEligibleCommands_AreGrantBearers()
        => Commands
            .Select(type => (type, declaration: AuthorizationDeclaration.For(type)))
            .Where(entry => entry.declaration.Permission is { } permission && PermissionCatalog.IsOverrideEligible(permission) && !entry.declaration.IsGrantBearer)
            .Select(entry => entry.type.FullName)
            .ShouldBeEmpty();

    [Fact]
    public void IdentityStepUpList_MatchesSecurityTable()
    {
        var identity = Commands.Where(type => type.Namespace?.StartsWith("YourPOS.Application.Identity", StringComparison.Ordinal) == true).ToList();

        identity.Where(type => type.IsDefined(typeof(RequiresStepUpAttribute), inherit: false)).Select(type => type.Name)
            .ShouldBe(IdentityStepUpCommands, ignoreOrder: true);
        identity.Single(type => type.Name == "UnlockUserCommand").IsDefined(typeof(RequiresStepUpAttribute), inherit: false).ShouldBeFalse();
    }

    [Fact]
    public void SessionGateAttributes_AreOnlyOnTheDocumentedRequests()
    {
        var all = TypeCollections.From(SourceAssemblies.UseCaseAssemblies).Where(type => UseCaseContracts.IsCommand(type) || UseCaseContracts.IsQuery(type)).ToList();

        all.Where(type => type.IsDefined(typeof(AllowedWhileLockedAttribute), inherit: false)).Select(type => type.Name)
            .ShouldBe(["UnlockSessionCommand", "LogoutCommand", "LockSessionCommand", "GetCurrentSessionQuery"], ignoreOrder: true);
        all.Where(type => type.IsDefined(typeof(AllowedBeforePasswordChangeAttribute), inherit: false)).Select(type => type.Name)
            .ShouldBe(["ChangeOwnPasswordCommand", "LogoutCommand", "LockSessionCommand", "UnlockSessionCommand", "ChangeOwnLanguageCommand", "GetCurrentSessionQuery"], ignoreOrder: true);
    }

    /// <summary>
    /// Deny by default (SECURITY.md §7.2): only the documented pre-login operations are anonymous. Phase 4 adds
    /// GetSignInContextQuery (D-A11); Phase 15 adds InstallInitialLicenseCommand, GetLicenseStatusQuery, GetDeviceRequestCodeQuery.
    /// </summary>
    [Fact]
    public void AnonymousRequests_AreOnlyTheDocumentedPreLoginOperations()
    {
        string[] allowed =
        [
            "LoginCommand", "CreateInitialOwnerCommand", "RecoverOwnerPasswordCommand", "GetSignInContextQuery",
            "CheckDatabaseHealthQuery", "GetDisplaySettingsQuery",
            "InstallInitialLicenseCommand", "GetLicenseStatusQuery", "GetDeviceRequestCodeQuery",
        ];

        TypeCollections.From(SourceAssemblies.UseCaseAssemblies)
            .Where(type => (UseCaseContracts.IsCommand(type) || UseCaseContracts.IsQuery(type)) && type.IsDefined(typeof(AllowAnonymousAttribute), inherit: false))
            .Select(type => type.Name)
            .Where(name => !allowed.Contains(name, StringComparer.Ordinal))
            .ShouldBeEmpty();
    }
}
