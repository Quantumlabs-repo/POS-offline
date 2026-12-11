using YourPOS.Application.Authorization;
using YourPOS.Application.Inventory;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// [RequiresStepUp] (SECURITY.md §6.5, P5-3): only meaningful on a permission-declared use case, and present on the U14 / R12
/// Owner-only commands together with [Transactional].
/// </summary>
public sealed class StepUpContractTests
{
    private static readonly IReadOnlyCollection<Type> SourceTypes = TypeCollections.From(SourceAssemblies.UseCaseAssemblies);

    [Fact]
    public void RequiresStepUp_IsOnlyUsedWithRequiresPermission()
        => SourceTypes
            .Where(type => type.IsDefined(typeof(RequiresStepUpAttribute), inherit: false)
                           && !type.IsDefined(typeof(RequiresPermissionAttribute), inherit: false))
            .Select(type => type.FullName)
            .ShouldBeEmpty();

    [Theory]
    [InlineData(typeof(CorrectAverageCostCommand), PermissionCodes.InventoryCostCorrect)]
    [InlineData(typeof(RebuildInventoryCacheCommand), PermissionCodes.InventoryReconcile)]
    public void OwnerOnlyInventoryCommands_AreStepUp_Transactional_AndNotOverrideEligible(Type command, string permission)
    {
        command.IsDefined(typeof(RequiresStepUpAttribute), inherit: false).ShouldBeTrue();
        command.IsDefined(typeof(TransactionalAttribute), inherit: false).ShouldBeTrue();
        ((RequiresPermissionAttribute)Attribute.GetCustomAttribute(command, typeof(RequiresPermissionAttribute))!).Permission.ShouldBe(permission);

        var definition = PermissionCatalog.Find(permission)!;
        definition.RequiresStepUp.ShouldBeTrue();
        definition.IsOverrideEligible.ShouldBeFalse();
        definition.DefaultRoles.ShouldBe([SystemRole.Owner]);
    }

    [Fact]
    public void StepUpUseCases_DeclareAStepUpPermission()
        => SourceTypes
            .Where(type => type.IsDefined(typeof(RequiresStepUpAttribute), inherit: false))
            .Select(type => (type, permission: ((RequiresPermissionAttribute?)Attribute.GetCustomAttribute(type, typeof(RequiresPermissionAttribute)))?.Permission))
            .Where(entry => entry.permission is null || !PermissionCatalog.RequiresStepUp(entry.permission))
            .Select(entry => $"{entry.type.FullName} has [RequiresStepUp] but its permission is not 'S' in SECURITY.md §7.2.")
            .ShouldBeEmpty();
}
