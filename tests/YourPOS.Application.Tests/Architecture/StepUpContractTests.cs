using YourPOS.Application.Authorization;
using YourPOS.Application.Inventory;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// [RequiresStepUp] on the U14 / R12 Owner-only inventory commands (the general grant contract is in GrantContractTests).
/// </summary>
public sealed class StepUpContractTests
{
    [Theory]
    [InlineData(typeof(CorrectAverageCostCommand), PermissionCodes.InventoryCostCorrect)]
    [InlineData(typeof(RebuildInventoryCacheCommand), PermissionCodes.InventoryReconcile)]
    public void OwnerOnlyInventoryCommands_AreStepUp_Transactional_AndNotOverrideEligible(Type command, string permission)
    {
        command.IsDefined(typeof(RequiresStepUpAttribute), inherit: false).ShouldBeTrue();
        typeof(IGrantBearer).IsAssignableFrom(command).ShouldBeTrue();
        command.IsDefined(typeof(TransactionalAttribute), inherit: false).ShouldBeTrue();
        ((RequiresPermissionAttribute)Attribute.GetCustomAttribute(command, typeof(RequiresPermissionAttribute))!).Permission.ShouldBe(permission);

        var definition = PermissionCatalog.Find(permission)!;
        definition.RequiresStepUp.ShouldBeTrue();
        definition.IsOverrideEligible.ShouldBeFalse();
        definition.DefaultRoles.ShouldBe([SystemRole.Owner]);
    }
}
