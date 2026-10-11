using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Catalog;

namespace YourPOS.Application.Tests.Catalog;

/// <summary>
/// The Phase 5 permission, step-up, license and cost-visibility rules through the REAL pipeline (SECURITY.md §6.5, §7.2;
/// LICENSING.md §6.2; P5-2, P5-3).
/// </summary>
public sealed class CatalogAuthorizationTests
{
    /// <summary>Every products.manage / categories.manage / inventory.adjust command (none is override-eligible).</summary>
    public static readonly TheoryData<string> ManageCommands =
    [
        "CreateProduct", "UpdateProduct", "ChangeProductPrice", "SetProductActive", "AddBarcode", "RemoveBarcode",
        "CreateCategory", "UpdateCategory", "SetCategoryActive", "AdjustStock",
    ];

    /// <summary>The Owner-only step-up commands.</summary>
    public static readonly TheoryData<string> StepUpCommands = ["CorrectAverageCost", "RebuildInventoryCache"];

    public static readonly TheoryData<string> Queries =
    [
        "FindProductByBarcode", "SearchProducts", "GetProductDetails", "ListProducts", "ListCategories",
        "GetStockLevels", "GetStockMovements", "GetLowStock",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(ManageCommands))]
    public async Task Cashier_IsForbidden_WithoutOverridePath(string command)
    {
        await using var harness = PipelineHarness.Create();
        var scenario = harness.SeedScenario();
        harness.SignInAs(SystemRole.Cashier);

        var result = await SendAsync(harness, scenario, command);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.Forbidden);
        harness.CatalogCalls.Calls.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
        harness.UnitOfWork.Events.ShouldBeEmpty();
        harness.Audit.Entries.Single().EventType.ShouldBe("permission.denied");
    }

    [Theory]
    [MemberData(nameof(ManageCommands))]
    public async Task Manager_IsAllowed(string command)
    {
        await using var harness = PipelineHarness.Create();
        var scenario = harness.SeedScenario();
        harness.SignInAs(SystemRole.Manager);

        var result = await SendAsync(harness, scenario, command);

        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        harness.AuditTrail.Entries.ShouldNotBeEmpty();
        harness.UnitOfWork.Events.ShouldBe(["Begin", "Save", "Commit", "Dispose"]);
    }

    [Theory]
    [MemberData(nameof(StepUpCommands))]
    public async Task StepUpCommand_ManagerAndCashier_AreForbidden_EvenWithAManagerOverrideGrant(string command)
    {
        foreach (var role in new[] { SystemRole.Manager, SystemRole.Cashier })
        {
            await using var harness = PipelineHarness.Create();
            var scenario = harness.SeedScenario();
            var userId = harness.SignInAs(role);
            GrantFor(harness, NameOf(command), OverrideGrantKind.Override, userId, Guid.CreateVersion7(), PermissionFor(command));
            var stepUp = GrantFor(harness, NameOf(command), OverrideGrantKind.StepUp, userId, userId, PermissionFor(command));

            var result = await SendAsync(harness, scenario, command, stepUp);

            result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
            result.Error.Code.ShouldBe(ErrorCodes.Forbidden, $"{role} → {command}");
            harness.CatalogCalls.Calls.ShouldBeEmpty();
        }
    }

    [Theory]
    [MemberData(nameof(StepUpCommands))]
    public async Task StepUpCommand_OwnerWithoutGrant_IsStepUpRequired(string command)
    {
        await using var harness = PipelineHarness.Create();
        var scenario = harness.SeedScenario();
        harness.SignInAs(SystemRole.Owner);

        var result = await SendAsync(harness, scenario, command);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.StepUpRequired);
        result.Error.Args!["Permission"].ShouldBe(PermissionFor(command));
        harness.CatalogCalls.Calls.ShouldBeEmpty();
        harness.UnitOfWork.Events.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(StepUpCommands))]
    public async Task StepUpCommand_OwnerWithStepUpGrant_RunsOnce_AndAuditCarriesTheApprover(string command)
    {
        await using var harness = PipelineHarness.Create();
        var scenario = harness.SeedScenario();
        var ownerId = harness.SignInAs(SystemRole.Owner);
        var grant = GrantFor(harness, NameOf(command), OverrideGrantKind.StepUp, ownerId, ownerId, PermissionFor(command));

        var first = await SendAsync(harness, scenario, command, grant);
        var second = await SendAsync(harness, scenario, command, grant);

        first.IsSuccess.ShouldBeTrue(first.Error?.Code);
        var audit = harness.AuditTrail.Entries.Single();
        audit.ApproverUserId.ShouldBe(ownerId);
        second.Error!.Code.ShouldBe(ErrorCodes.StepUpRequired, "a step-up grant is single use");
    }

    [Theory]
    [MemberData(nameof(StepUpCommands))]
    public async Task StepUpCommand_GrantFromAnotherApprover_DoesNotSatisfyStepUp(string command)
    {
        await using var harness = PipelineHarness.Create();
        var scenario = harness.SeedScenario();
        var ownerId = harness.SignInAs(SystemRole.Owner);
        var overrideGrant = GrantFor(harness, NameOf(command), OverrideGrantKind.Override, ownerId, Guid.CreateVersion7(), PermissionFor(command));

        var result = await SendAsync(harness, scenario, command, overrideGrant);

        result.Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
        harness.CatalogCalls.Calls.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    /// <summary>
    /// A grant is bound to its request type (Phase 4, D-A3): a step-up grant issued for the OTHER step-up command is refused,
    /// and an unrelated override grant for the same permission is neither consumed nor used.
    /// </summary>
    [Theory]
    [MemberData(nameof(StepUpCommands))]
    public async Task StepUpCommand_GrantForAnotherCommand_IsRefused_AndKept(string command)
    {
        await using var harness = PipelineHarness.Create();
        var scenario = harness.SeedScenario();
        var ownerId = harness.SignInAs(SystemRole.Owner);
        var other = command == "CorrectAverageCost" ? "RebuildInventoryCache" : "CorrectAverageCost";
        var wrong = GrantFor(harness, NameOf(other), OverrideGrantKind.StepUp, ownerId, ownerId, PermissionFor(command));

        var result = await SendAsync(harness, scenario, command, wrong);

        result.Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
        harness.CatalogCalls.Calls.ShouldBeEmpty();
        harness.Services.GetRequiredService<IOverrideGrantStore>()
            .TryPeek(wrong, PermissionFor(command), ownerId, NameOf(other), out _).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(ManageCommands))]
    [MemberData(nameof(StepUpCommands))]
    public async Task RestrictedOrInvalidLicense_BlocksEveryNewCommand(string command)
    {
        foreach (var mode in new[] { LicenseMode.Restricted, LicenseMode.Invalid })
        {
            await using var harness = PipelineHarness.Create();
            var scenario = harness.SeedScenario();
            var ownerId = harness.SignInAs(SystemRole.Owner);
            var grant = command is "CorrectAverageCost" or "RebuildInventoryCache"
                ? GrantFor(harness, NameOf(command), OverrideGrantKind.StepUp, ownerId, ownerId, PermissionFor(command))
                : (Guid?)null;
            harness.License.Set(mode, LicenseReason.Expired);

            var result = await SendAsync(harness, scenario, command, grant);

            result.Error!.Category.ShouldBe(ErrorCategory.LicenseRestricted);
            result.Error.Code.ShouldBe(ErrorCodes.LicenseRestricted, $"{command} in {mode}");
            harness.CatalogCalls.Calls.ShouldBeEmpty();
            harness.AuditTrail.Entries.ShouldBeEmpty();
            harness.UnitOfWork.Events.ShouldBeEmpty();
        }
    }

    [Theory]
    [MemberData(nameof(Queries))]
    public async Task RestrictedOrInvalidLicense_NeverBlocksTheNewQueries(string query)
    {
        foreach (var mode in new[] { LicenseMode.Restricted, LicenseMode.Invalid })
        {
            await using var harness = PipelineHarness.Create();
            harness.SignInAs(SystemRole.Cashier);
            harness.License.Set(mode, LicenseReason.Expired);
            harness.Services.GetRequiredService<FakeCatalogQueries>().BarcodeResult =
                new ProductLookupDto(Guid.CreateVersion7(), "Water", null, "123", SaleUnit.Each, 1m, 0m, true, 1m);

            var result = await QueryAsync(harness, query);

            result.IsSuccess.ShouldBeTrue($"{query} in {mode}: {result.Error?.Code}");
        }
    }

    [Fact]
    public async Task CostVisibility_CashierGetsNoCost_ManagerGetsCost()
    {
        foreach (var (role, seesCost) in new[] { (SystemRole.Cashier, false), (SystemRole.Manager, true), (SystemRole.Owner, true) })
        {
            await using var harness = PipelineHarness.Create();
            harness.SignInAs(role);
            var catalog = harness.Services.GetRequiredService<FakeCatalogQueries>();
            var inventory = harness.Services.GetRequiredService<FakeInventoryQueries>();

            var search = (await harness.Dispatcher.QueryAsync(new SearchProductsQuery("water"), Ct)).Value;
            var details = (await harness.Dispatcher.QueryAsync(new GetProductDetailsQuery(Guid.CreateVersion7()), Ct)).Value;
            var list = (await harness.Dispatcher.QueryAsync(new ListProductsQuery(), Ct)).Value;
            var levels = (await harness.Dispatcher.QueryAsync(new GetStockLevelsQuery(), Ct)).Value;
            var movements = (await harness.Dispatcher.QueryAsync(new GetStockMovementsQuery(), Ct)).Value;
            var low = (await harness.Dispatcher.QueryAsync(new GetLowStockQuery(), Ct)).Value;

            catalog.IncludeCostCalls.ShouldBe([seesCost, seesCost, seesCost], role.ToString());
            inventory.IncludeCostCalls.ShouldBe([seesCost, seesCost, seesCost], role.ToString());
            (search.Single().AverageCost is not null).ShouldBe(seesCost);
            (details.AverageCost is not null).ShouldBe(seesCost);
            (list.Items.Single().AverageCost is not null).ShouldBe(seesCost);
            (levels.Items.Single().AverageCost is not null).ShouldBe(seesCost);
            (levels.Items.Single().StockValue is not null).ShouldBe(seesCost);
            (movements.Items.Single().UnitCost is not null).ShouldBe(seesCost);
            (low.Single().StockValue is not null).ShouldBe(seesCost);
        }
    }

    [Fact]
    public async Task CostVisibility_ProfitReportPermission_AloneRevealsCost()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.ProductsView, PermissionCodes.InventoryView, PermissionCodes.ReportsProfitView);

        var details = await harness.Dispatcher.QueryAsync(new GetProductDetailsQuery(Guid.CreateVersion7()), Ct);
        var movements = await harness.Dispatcher.QueryAsync(new GetStockMovementsQuery(), Ct);

        details.Value.AverageCost.ShouldBe(FakeCatalogQueries.AverageCost);
        movements.Value.Items.Single().UnitCost.ShouldBe(FakeInventoryQueries.AverageCost);
    }

    [Fact]
    public async Task StockMovements_RequireInventoryView()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.ProductsView);

        var result = await harness.Dispatcher.QueryAsync(new GetStockMovementsQuery(), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.Forbidden);
    }

    private static string PermissionFor(string command) => command switch
    {
        "CorrectAverageCost" => PermissionCodes.InventoryCostCorrect,
        "RebuildInventoryCache" => PermissionCodes.InventoryReconcile,
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, null),
    };

    private static string NameOf(string command) => command + "Command";

    private static Guid GrantFor(PipelineHarness harness, string requestName, OverrideGrantKind kind, Guid requester, Guid approver, string permission)
        => harness.GrantForName(requestName, kind, requester, approver, permission);

    /// <summary>Dispatches a valid instance of <paramref name="command"/> against the seeded scenario.</summary>
    private static async Task<Result> SendAsync(PipelineHarness harness, CatalogScenario s, string command, Guid? grantId = null)
    {
        var dispatcher = harness.Dispatcher;
        var productId = s.Product.Id;
        switch (command)
        {
            case "CreateProduct":
                return await dispatcher.SendAsync(new CreateProductCommand("Tea", null, null, SaleUnit.Each, 2m, null, null, null), Ct);
            case "UpdateProduct":
                return await dispatcher.SendAsync(new UpdateProductCommand(productId, "Water 2L", "WAT-1", null, SaleUnit.Each, 0m, null), Ct);
            case "ChangeProductPrice":
                return await dispatcher.SendAsync(new ChangeProductPriceCommand(productId, 2.25m), Ct);
            case "SetProductActive":
                return await dispatcher.SendAsync(new SetProductActiveCommand(productId, false), Ct);
            case "AddBarcode":
                return await dispatcher.SendAsync(new AddBarcodeCommand(productId, "5000999"), Ct);
            case "RemoveBarcode":
                return await dispatcher.SendAsync(new RemoveBarcodeCommand(productId, CatalogHarnessExtensions.SeededBarcode), Ct);
            case "CreateCategory":
                return await dispatcher.SendAsync(new CreateCategoryCommand("Snacks"), Ct);
            case "UpdateCategory":
                return await dispatcher.SendAsync(new UpdateCategoryCommand(s.Category.Id, "Beverages"), Ct);
            case "SetCategoryActive":
                return await dispatcher.SendAsync(new SetCategoryActiveCommand(s.Category.Id, false), Ct);
            case "AdjustStock":
                return await dispatcher.SendAsync(new AdjustStockCommand(productId, StockAdjustmentKind.Increase, 2m, null, "found in back room"), Ct);
            case "CorrectAverageCost":
                return await dispatcher.SendAsync(new CorrectAverageCostCommand(productId, 5m, "supplier invoice fix", grantId), Ct);
            case "RebuildInventoryCache":
                harness.Inventory.Ledger[productId] = 7m;
                return await dispatcher.SendAsync(new RebuildInventoryCacheCommand([productId], grantId), Ct);
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command, null);
        }
    }

    private static async Task<Result> QueryAsync(PipelineHarness harness, string query)
    {
        var dispatcher = harness.Dispatcher;
        return query switch
        {
            "FindProductByBarcode" => await dispatcher.QueryAsync(new FindProductByBarcodeQuery("123"), Ct),
            "SearchProducts" => await dispatcher.QueryAsync(new SearchProductsQuery("water"), Ct),
            "GetProductDetails" => await dispatcher.QueryAsync(new GetProductDetailsQuery(Guid.CreateVersion7()), Ct),
            "ListProducts" => await dispatcher.QueryAsync(new ListProductsQuery(), Ct),
            "ListCategories" => await dispatcher.QueryAsync(new ListCategoriesQuery(), Ct),
            "GetStockLevels" => await dispatcher.QueryAsync(new GetStockLevelsQuery(), Ct),
            "GetStockMovements" => await dispatcher.QueryAsync(new GetStockMovementsQuery(), Ct),
            "GetLowStock" => await dispatcher.QueryAsync(new GetLowStockQuery(), Ct),
            _ => throw new ArgumentOutOfRangeException(nameof(query), query, null),
        };
    }
}
