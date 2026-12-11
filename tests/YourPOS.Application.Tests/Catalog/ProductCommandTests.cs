using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;
using Microsoft.Extensions.DependencyInjection;

namespace YourPOS.Application.Tests.Catalog;

/// <summary>Product command handlers over the fakes, dispatched through the real pipeline as a Manager (ARCHITECTURE §3.1, P5-1, P5-4).</summary>
public sealed class ProductCommandTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- CreateProduct ----

    [Fact]
    public async Task Create_AddsProductWithZeroStockRow_NormalizedBarcodes_AndAudit()
    {
        await using var harness = Signed();
        var category = harness.SeedCategory();

        var result = await harness.Dispatcher.SendAsync(
            new CreateProductCommand("  Tea  ", " tea-01 ", category.Id, SaleUnit.Kg, 3.5m, 11m, 2m, [" 6290001 ", "ABC-9"]), Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        var product = harness.Products.Added.Single();
        product.Id.ShouldBe(result.Value);
        product.Name.ShouldBe("Tea");
        product.Sku!.Value.Value.ShouldBe("TEA-01");
        product.CategoryId.ShouldBe(category.Id);
        product.AverageCost.ShouldBe(Money.Zero);
        product.Barcodes.Select(barcode => barcode.Code.Value).ShouldBe(["6290001", "ABC-9"]);
        var item = harness.Inventory.Added.Single();
        item.ProductId.ShouldBe(product.Id);
        item.QuantityOnHand.ShouldBe(Quantity.Zero);
        harness.Inventory.Movements.ShouldBeEmpty();

        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.ProductCreated);
        audit.EntityType.ShouldBe(AuditEntityTypes.Product);
        audit.EntityId.ShouldBe(product.Id.ToString());
        audit.Metadata["sku"].ShouldBe("TEA-01");
        audit.Metadata["saleUnit"].ShouldBe("KG");
        audit.Metadata["salePrice"].ShouldBe(3.5m);
        audit.Metadata["taxRatePercent"].ShouldBe(11m);
        audit.Metadata["minStock"].ShouldBe(2m);
        audit.Metadata["barcodes"].ShouldBe(new[] { "6290001", "ABC-9" });
    }

    [Fact]
    public async Task Create_WithoutTaxRate_UsesTheStoreDefault()
    {
        await using var harness = Signed();
        harness.Services.GetRequiredService<FakeStoreSettings>().Tax = new TaxDefaults(true, true, new Percentage(16m));

        var defaulted = await harness.Dispatcher.SendAsync(Create("Tea"), Ct);
        var explicitRate = await harness.Dispatcher.SendAsync(Create("Coffee") with { TaxRatePercent = 0m }, Ct);

        harness.Products.Get(defaulted.Value).TaxRate.Value.ShouldBe(16m);
        harness.Products.Get(explicitRate.Value).TaxRate.Value.ShouldBe(0m);
    }

    [Fact]
    public async Task Create_DuplicateBarcodeWithinTheRequest_IsConflict_AndCreatesNothing()
    {
        await using var harness = Signed();

        var result = await harness.Dispatcher.SendAsync(Create("Tea") with { Barcodes = ["123", " 123 "] }, Ct);

        AssertFailure(result, ErrorCategory.Conflict, CatalogErrors.DuplicateBarcode);
        AssertNothingWritten(harness);
    }

    [Fact]
    public async Task Create_BarcodeUsedByAnotherProduct_IsConflict()
    {
        await using var harness = Signed();
        harness.SeedProduct(barcodes: ["123"]);

        var result = await harness.Dispatcher.SendAsync(Create("Tea") with { Barcodes = ["123"] }, Ct);

        AssertFailure(result, ErrorCategory.Conflict, CatalogErrors.DuplicateBarcode);
        AssertNothingWritten(harness);
    }

    [Fact]
    public async Task Create_DuplicateSku_CaseInsensitive_IsConflict()
    {
        await using var harness = Signed();
        harness.SeedProduct(sku: "TEA-01");

        var result = await harness.Dispatcher.SendAsync(Create("Tea") with { Sku = "tea-01" }, Ct);

        AssertFailure(result, ErrorCategory.Conflict, CatalogErrors.DuplicateSku);
        AssertNothingWritten(harness);
    }

    [Fact]
    public async Task Create_InMissingOrInactiveCategory_Fails()
    {
        await using var harness = Signed();
        var inactive = harness.SeedCategory("Old", active: false);

        var missing = await harness.Dispatcher.SendAsync(Create("Tea") with { CategoryId = Guid.CreateVersion7() }, Ct);
        var deactivated = await harness.Dispatcher.SendAsync(Create("Tea") with { CategoryId = inactive.Id }, Ct);

        AssertFailure(missing, ErrorCategory.NotFound, CatalogErrors.CategoryNotFound);
        AssertFailure(deactivated, ErrorCategory.BusinessRule, CatalogErrors.CategoryInactive);
        AssertNothingWritten(harness);
    }

    // ---- UpdateProduct ----

    [Fact]
    public async Task Update_AuditsOnlyTheChangedFields()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct(sku: "WAT-1");
        var category = harness.SeedCategory();

        var result = await harness.Dispatcher.SendAsync(
            new UpdateProductCommand(product.Id, product.Name, "wat-1", category.Id, SaleUnit.Each, 5m, null), Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        product.CategoryId.ShouldBe(category.Id);
        product.TaxRate.Value.ShouldBe(5m);
        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.ProductUpdated);
        var changes = (IReadOnlyDictionary<string, object?>)audit.Metadata["changes"]!;
        changes.Keys.Order(StringComparer.Ordinal).ShouldBe(["categoryId", "taxRatePercent"]);
        ((IReadOnlyDictionary<string, object?>)changes["taxRatePercent"]!)["old"].ShouldBe(0m);
        ((IReadOnlyDictionary<string, object?>)changes["taxRatePercent"]!)["new"].ShouldBe(5m);
    }

    [Fact]
    public async Task Update_WithNothingChanged_WritesNoAudit()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct(sku: "WAT-1");

        var result = await harness.Dispatcher.SendAsync(
            new UpdateProductCommand(product.Id, $" {product.Name} ", "WAT-1", null, product.SaleUnit, 0m, null), Ct);

        result.IsSuccess.ShouldBeTrue();
        harness.AuditTrail.Entries.ShouldBeEmpty();
        harness.Products.SkuChecks.ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_ToEach_WithFractionalStock_IsRefused_AndChangesNothing()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct(onHand: 2.5m, saleUnit: SaleUnit.Kg);

        var result = await harness.Dispatcher.SendAsync(
            new UpdateProductCommand(product.Id, "Renamed", null, null, SaleUnit.Each, 0m, null), Ct);

        AssertFailure(result, ErrorCategory.BusinessRule, InventoryErrors.QuantityMustBeIntegral);
        product.SaleUnit.ShouldBe(SaleUnit.Kg);
        product.Name.ShouldNotBe("Renamed");
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_ToEach_WithWholeStock_IsAllowed()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct(onHand: 3m, saleUnit: SaleUnit.Kg);

        var result = await harness.Dispatcher.SendAsync(
            new UpdateProductCommand(product.Id, product.Name, null, null, SaleUnit.Each, 0m, null), Ct);

        result.IsSuccess.ShouldBeTrue();
        product.SaleUnit.ShouldBe(SaleUnit.Each);
    }

    [Fact]
    public async Task Update_SkuOfAnotherProduct_IsConflict_ButOwnSkuIsNot()
    {
        await using var harness = Signed();
        harness.SeedProduct(sku: "TAKEN");
        var (product, _) = harness.SeedProduct(sku: "MINE");

        var taken = await harness.Dispatcher.SendAsync(new UpdateProductCommand(product.Id, product.Name, "taken", null, SaleUnit.Each, 0m, null), Ct);

        AssertFailure(taken, ErrorCategory.Conflict, CatalogErrors.DuplicateSku);
        product.Sku!.Value.Value.ShouldBe("MINE");
    }

    [Fact]
    public async Task Update_IntoInactiveCategory_IsRefused_ButStayingInIt_IsAllowed()
    {
        await using var harness = Signed();
        var inactive = harness.SeedCategory("Old", active: false);
        var product = CatalogTestData.Product(categoryId: inactive.Id);
        harness.Products.Seed(product);
        harness.Inventory.Seed(CatalogTestData.Stock(product.Id, 0m));
        var (other, _) = harness.SeedProduct();

        var stay = await harness.Dispatcher.SendAsync(new UpdateProductCommand(product.Id, "Kept", null, inactive.Id, SaleUnit.Each, 0m, null), Ct);
        var move = await harness.Dispatcher.SendAsync(new UpdateProductCommand(other.Id, other.Name, null, inactive.Id, SaleUnit.Each, 0m, null), Ct);

        stay.IsSuccess.ShouldBeTrue(stay.Error?.Code);
        AssertFailure(move, ErrorCategory.BusinessRule, CatalogErrors.CategoryInactive);
    }

    [Fact]
    public async Task Update_MissingProduct_IsNotFound()
    {
        await using var harness = Signed();

        var result = await harness.Dispatcher.SendAsync(new UpdateProductCommand(Guid.CreateVersion7(), "X", null, null, SaleUnit.Each, 0m, null), Ct);

        AssertFailure(result, ErrorCategory.NotFound, CatalogErrors.ProductNotFound);
    }

    // ---- ChangeProductPrice ----

    [Fact]
    public async Task ChangePrice_AuditsOldAndNew()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct();

        var result = await harness.Dispatcher.SendAsync(new ChangeProductPriceCommand(product.Id, 2.75m), Ct);

        result.IsSuccess.ShouldBeTrue();
        product.SalePrice.Amount.ShouldBe(2.75m);
        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.ProductPriceChanged);
        audit.Metadata["oldPrice"].ShouldBe(1.5m);
        audit.Metadata["newPrice"].ShouldBe(2.75m);
    }

    [Fact]
    public async Task ChangePrice_ToTheSamePrice_IsANoOp()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct();
        var updatedAt = product.UpdatedAt;

        var result = await harness.Dispatcher.SendAsync(new ChangeProductPriceCommand(product.Id, 1.500m), Ct);

        result.IsSuccess.ShouldBeTrue();
        product.UpdatedAt.ShouldBe(updatedAt);
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    // ---- SetProductActive ----

    [Fact]
    public async Task SetActive_AuditsDeactivationAndActivation_AndAlreadyInStateIsANoOp()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct();

        (await harness.Dispatcher.SendAsync(new SetProductActiveCommand(product.Id, true), Ct)).IsSuccess.ShouldBeTrue();
        harness.AuditTrail.Entries.ShouldBeEmpty();

        (await harness.Dispatcher.SendAsync(new SetProductActiveCommand(product.Id, false), Ct)).IsSuccess.ShouldBeTrue();
        product.IsActive.ShouldBeFalse();
        (await harness.Dispatcher.SendAsync(new SetProductActiveCommand(product.Id, false), Ct)).IsSuccess.ShouldBeTrue();
        (await harness.Dispatcher.SendAsync(new SetProductActiveCommand(product.Id, true), Ct)).IsSuccess.ShouldBeTrue();

        product.IsActive.ShouldBeTrue();
        harness.AuditTrail.Entries.Select(entry => entry.EventType)
            .ShouldBe([StockAuditEvents.ProductDeactivated, StockAuditEvents.ProductActivated]);
    }

    // ---- Barcodes ----

    [Fact]
    public async Task AddBarcode_NormalizesAndAudits()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct();

        var result = await harness.Dispatcher.SendAsync(new AddBarcodeCommand(product.Id, "  777 "), Ct);

        result.IsSuccess.ShouldBeTrue();
        product.Barcodes.Single().Code.Value.ShouldBe("777");
        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.ProductBarcodeAdded);
        audit.Metadata["barcode"].ShouldBe("777");
    }

    [Fact]
    public async Task AddBarcode_AlreadyOnThisOrAnotherProduct_IsConflict()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct(barcodes: ["111"]);
        harness.SeedProduct(barcodes: ["222"]);

        var own = await harness.Dispatcher.SendAsync(new AddBarcodeCommand(product.Id, "111"), Ct);
        var other = await harness.Dispatcher.SendAsync(new AddBarcodeCommand(product.Id, "222"), Ct);

        AssertFailure(own, ErrorCategory.Conflict, CatalogErrors.DuplicateBarcode);
        AssertFailure(other, ErrorCategory.Conflict, CatalogErrors.DuplicateBarcode);
        product.Barcodes.Count.ShouldBe(1);
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task RemoveBarcode_RemovesAndAudits_UnknownIsNotFound()
    {
        await using var harness = Signed();
        var (product, _) = harness.SeedProduct(barcodes: ["111", "333"]);

        var removed = await harness.Dispatcher.SendAsync(new RemoveBarcodeCommand(product.Id, " 111"), Ct);
        var unknown = await harness.Dispatcher.SendAsync(new RemoveBarcodeCommand(product.Id, "999"), Ct);

        removed.IsSuccess.ShouldBeTrue();
        product.Barcodes.Select(barcode => barcode.Code.Value).ShouldBe(["333"]);
        AssertFailure(unknown, ErrorCategory.NotFound, CatalogErrors.BarcodeNotFound);
        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.ProductBarcodeRemoved);
        audit.Metadata["barcode"].ShouldBe("111");
    }

    // ---- Lock before load (B6, P5-4) ----

    [Fact]
    public async Task EveryProductEdit_LocksTheInventoryRow_BeforeLoadingTheProduct()
    {
        var edits = new Func<Product, object>[]
        {
            p => new UpdateProductCommand(p.Id, "Renamed", null, null, SaleUnit.Each, 0m, null),
            p => new ChangeProductPriceCommand(p.Id, 9m),
            p => new SetProductActiveCommand(p.Id, false),
            p => new AddBarcodeCommand(p.Id, "424242"),
            p => new RemoveBarcodeCommand(p.Id, "111"),
        };

        foreach (var edit in edits)
        {
            await using var harness = Signed();
            var (product, _) = harness.SeedProduct(barcodes: ["111"]);
            var command = edit(product);

            var result = command switch
            {
                UpdateProductCommand c => await harness.Dispatcher.SendAsync(c, Ct),
                ChangeProductPriceCommand c => await harness.Dispatcher.SendAsync(c, Ct),
                SetProductActiveCommand c => await harness.Dispatcher.SendAsync(c, Ct),
                AddBarcodeCommand c => await harness.Dispatcher.SendAsync(c, Ct),
                RemoveBarcodeCommand c => await harness.Dispatcher.SendAsync(c, Ct),
                _ => throw new InvalidOperationException(),
            };

            result.IsSuccess.ShouldBeTrue($"{command.GetType().Name}: {result.Error?.Code}");
            AssertLockedBeforeLoad(harness, product.Id, command.GetType().Name);
        }
    }

    internal static void AssertLockedBeforeLoad(PipelineHarness harness, Guid productId, string context)
    {
        var calls = harness.CatalogCalls.Calls;
        calls.ShouldNotBeEmpty(context);
        calls[0].ShouldBe(CatalogCallLog.InventoryLock, context);
        calls.ShouldContain(call => call == CatalogCallLog.ProductGet || call == CatalogCallLog.ProductGetMany, context);
        harness.Inventory.LockedIds.ShouldBe([productId], context);
    }

    private static PipelineHarness Signed()
    {
        var harness = PipelineHarness.Create();
        harness.SignInAs(SystemRole.Manager);
        return harness;
    }

    private static CreateProductCommand Create(string name)
        => new(name, null, null, SaleUnit.Each, 1m, null, null, null);

    private static void AssertFailure(Result result, ErrorCategory category, string code)
    {
        result.IsFailure.ShouldBeTrue();
        result.Error!.Category.ShouldBe(category);
        result.Error.Code.ShouldBe(code);
    }

    private static void AssertNothingWritten(PipelineHarness harness)
    {
        harness.Products.Added.ShouldBeEmpty();
        harness.Inventory.Added.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
        harness.UnitOfWork.Events.ShouldNotContain("Commit");
    }
}
