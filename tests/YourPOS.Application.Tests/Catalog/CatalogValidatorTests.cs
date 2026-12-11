using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Validation;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Tests.Catalog;

/// <summary>
/// Table-driven structural validation of every Phase 5 command and query (ARCHITECTURE §9.2): each invalid input maps to
/// its documented field code, and a valid baseline produces no error at all.
/// </summary>
public sealed class CatalogValidatorTests
{
    private static readonly Guid Id = Guid.CreateVersion7();
    private static readonly string LongName = new('n', Product.NameMaxLength + 1);

    [Fact]
    public void CreateProduct()
    {
        var valid = new CreateProductCommand("Tea", "TEA-1", Id, SaleUnit.Each, 1m, 11m, 2m, ["123"]);
        Check(new CreateProductCommandValidator(), valid,
        [
            (valid with { Name = "  " }, nameof(CreateProductCommand.Name), CatalogErrors.InvalidName),
            (valid with { Name = LongName }, nameof(CreateProductCommand.Name), CatalogErrors.InvalidName),
            (valid with { Sku = "bad sku!" }, nameof(CreateProductCommand.Sku), CatalogErrors.InvalidSku),
            (valid with { CategoryId = Guid.Empty }, nameof(CreateProductCommand.CategoryId), ValidationCodes.Required),
            (valid with { SaleUnit = (SaleUnit)42 }, nameof(CreateProductCommand.SaleUnit), ValidationCodes.InvalidOption),
            (valid with { SalePrice = -0.01m }, nameof(CreateProductCommand.SalePrice), CatalogErrors.InvalidPrice),
            (valid with { SalePrice = 1.00001m }, nameof(CreateProductCommand.SalePrice), CatalogErrors.InvalidPrice),
            (valid with { TaxRatePercent = 100.5m }, nameof(CreateProductCommand.TaxRatePercent), CatalogErrors.InvalidTaxRate),
            (valid with { MinStock = -1m }, nameof(CreateProductCommand.MinStock), CatalogErrors.InvalidMinStock),
            (valid with { MinStock = 0.0001m }, nameof(CreateProductCommand.MinStock), CatalogErrors.InvalidMinStock),
            (valid with { Barcodes = ["12 3"] }, nameof(CreateProductCommand.Barcodes), CatalogErrors.InvalidBarcode),
            (valid with { Barcodes = [""] }, nameof(CreateProductCommand.Barcodes), CatalogErrors.InvalidBarcode),
        ]);

        // Optional fields may be omitted.
        Errors(new CreateProductCommandValidator(), valid with { Sku = " ", CategoryId = null, TaxRatePercent = null, MinStock = null, Barcodes = null })
            .ShouldBeEmpty();
    }

    [Fact]
    public void UpdateProduct()
    {
        var valid = new UpdateProductCommand(Id, "Tea", null, null, SaleUnit.Kg, 0m, null);
        Check(new UpdateProductCommandValidator(), valid,
        [
            (valid with { ProductId = Guid.Empty }, nameof(UpdateProductCommand.ProductId), ValidationCodes.Required),
            (valid with { Name = "" }, nameof(UpdateProductCommand.Name), CatalogErrors.InvalidName),
            (valid with { Sku = "Ä" }, nameof(UpdateProductCommand.Sku), CatalogErrors.InvalidSku),
            (valid with { CategoryId = Guid.Empty }, nameof(UpdateProductCommand.CategoryId), ValidationCodes.Required),
            (valid with { SaleUnit = (SaleUnit)(-1) }, nameof(UpdateProductCommand.SaleUnit), ValidationCodes.InvalidOption),
            (valid with { TaxRatePercent = -1m }, nameof(UpdateProductCommand.TaxRatePercent), CatalogErrors.InvalidTaxRate),
            (valid with { MinStock = -0.001m }, nameof(UpdateProductCommand.MinStock), CatalogErrors.InvalidMinStock),
        ]);
    }

    [Fact]
    public void ProductPriceActivationAndBarcodes()
    {
        var price = new ChangeProductPriceCommand(Id, 2m);
        Check(new ChangeProductPriceCommandValidator(), price,
        [
            (price with { ProductId = Guid.Empty }, nameof(ChangeProductPriceCommand.ProductId), ValidationCodes.Required),
            (price with { NewSalePrice = -1m }, nameof(ChangeProductPriceCommand.NewSalePrice), CatalogErrors.InvalidPrice),
        ]);

        var active = new SetProductActiveCommand(Id, true);
        Check(new SetProductActiveCommandValidator(), active,
            [(active with { ProductId = Guid.Empty }, nameof(SetProductActiveCommand.ProductId), ValidationCodes.Required)]);

        var add = new AddBarcodeCommand(Id, "123");
        Check(new AddBarcodeCommandValidator(), add,
        [
            (add with { ProductId = Guid.Empty }, nameof(AddBarcodeCommand.ProductId), ValidationCodes.Required),
            (add with { Code = new string('1', 65) }, nameof(AddBarcodeCommand.Code), CatalogErrors.InvalidBarcode),
            (add with { Code = "١٢٣" }, nameof(AddBarcodeCommand.Code), CatalogErrors.InvalidBarcode),
        ]);

        var remove = new RemoveBarcodeCommand(Id, "123");
        Check(new RemoveBarcodeCommandValidator(), remove,
        [
            (remove with { ProductId = Guid.Empty }, nameof(RemoveBarcodeCommand.ProductId), ValidationCodes.Required),
            (remove with { Code = " " }, nameof(RemoveBarcodeCommand.Code), CatalogErrors.InvalidBarcode),
        ]);
    }

    [Fact]
    public void Categories()
    {
        var create = new CreateCategoryCommand("Drinks");
        Check(new CreateCategoryCommandValidator(), create,
        [
            (create with { Name = " " }, nameof(CreateCategoryCommand.Name), CatalogErrors.InvalidName),
            (create with { Name = new string('c', Category.NameMaxLength + 1) }, nameof(CreateCategoryCommand.Name), CatalogErrors.InvalidName),
        ]);

        var update = new UpdateCategoryCommand(Id, "Drinks");
        Check(new UpdateCategoryCommandValidator(), update,
        [
            (update with { CategoryId = Guid.Empty }, nameof(UpdateCategoryCommand.CategoryId), ValidationCodes.Required),
            (update with { Name = "" }, nameof(UpdateCategoryCommand.Name), CatalogErrors.InvalidName),
        ]);

        var active = new SetCategoryActiveCommand(Id, false);
        Check(new SetCategoryActiveCommandValidator(), active,
            [(active with { CategoryId = Guid.Empty }, nameof(SetCategoryActiveCommand.CategoryId), ValidationCodes.Required)]);
    }

    [Fact]
    public void CatalogQueries()
    {
        var scan = new FindProductByBarcodeQuery("123");
        Check(new FindProductByBarcodeQueryValidator(), scan,
            [(scan with { Code = "a b" }, nameof(FindProductByBarcodeQuery.Code), CatalogErrors.InvalidBarcode)]);

        var search = new SearchProductsQuery("tea");
        Check(new SearchProductsQueryValidator(), search,
        [
            (search with { Limit = 0 }, nameof(SearchProductsQuery.Limit), ValidationCodes.OutOfRange),
            (search with { Limit = Paging.MaxPageSize + 1 }, nameof(SearchProductsQuery.Limit), ValidationCodes.OutOfRange),
        ]);

        var details = new GetProductDetailsQuery(Id);
        Check(new GetProductDetailsQueryValidator(), details,
            [(details with { ProductId = Guid.Empty }, nameof(GetProductDetailsQuery.ProductId), ValidationCodes.Required)]);

        var list = new ListProductsQuery();
        Check(new ListProductsQueryValidator(), list,
        [
            (list with { Page = 0 }, nameof(ListProductsQuery.Page), ValidationCodes.OutOfRange),
            (list with { PageSize = 0 }, nameof(ListProductsQuery.PageSize), ValidationCodes.OutOfRange),
            (list with { PageSize = Paging.MaxPageSize + 1 }, nameof(ListProductsQuery.PageSize), ValidationCodes.OutOfRange),
            (list with { Status = (ProductStatusFilter)9 }, nameof(ListProductsQuery.Status), ValidationCodes.InvalidOption),
            (list with { SortBy = (ProductSortField)9 }, nameof(ListProductsQuery.SortBy), ValidationCodes.InvalidOption),
            (list with { Direction = (Common.SortDirection)9 }, nameof(ListProductsQuery.Direction), ValidationCodes.InvalidOption),
        ]);
    }

    [Fact]
    public void AdjustStock()
    {
        var valid = new AdjustStockCommand(Id, StockAdjustmentKind.Increase, 1m, null, "found");
        Check(new AdjustStockCommandValidator(), valid,
        [
            (valid with { ProductId = Guid.Empty }, nameof(AdjustStockCommand.ProductId), ValidationCodes.Required),
            (valid with { Kind = (StockAdjustmentKind)99 }, nameof(AdjustStockCommand.Kind), ValidationCodes.InvalidOption),
            (valid with { Quantity = 0m }, nameof(AdjustStockCommand.Quantity), InventoryErrors.InvalidQuantity),
            (valid with { Quantity = -1m }, nameof(AdjustStockCommand.Quantity), InventoryErrors.InvalidQuantity),
            (valid with { Quantity = 1.0001m }, nameof(AdjustStockCommand.Quantity), InventoryErrors.InvalidQuantity),
            (valid with { Kind = StockAdjustmentKind.CountedQuantity, Quantity = -1m }, nameof(AdjustStockCommand.Quantity), InventoryErrors.InvalidQuantity),
            (valid with { UnitCost = 1m }, nameof(AdjustStockCommand.UnitCost), InventoryErrors.UnitCostNotAllowed),
            (valid with { Reason = null }, nameof(AdjustStockCommand.Reason), InventoryErrors.ReasonRequired),
            (valid with { Reason = new string('r', StockMovement.ReasonMaxLength + 1) }, nameof(AdjustStockCommand.Reason), InventoryErrors.ReasonTooLong),
            (valid with { Kind = StockAdjustmentKind.InitialStock, Reason = null }, nameof(AdjustStockCommand.UnitCost), InventoryErrors.UnitCostRequired),
            (valid with { Kind = StockAdjustmentKind.InitialStock, UnitCost = 0.00001m }, nameof(AdjustStockCommand.UnitCost), InventoryErrors.InvalidUnitCost),
        ]);

        // A count of zero and an initial stock without reason are valid.
        Errors(new AdjustStockCommandValidator(), valid with { Kind = StockAdjustmentKind.CountedQuantity, Quantity = 0m }).ShouldBeEmpty();
        Errors(new AdjustStockCommandValidator(), valid with { Kind = StockAdjustmentKind.InitialStock, UnitCost = 0m, Reason = null }).ShouldBeEmpty();
    }

    [Fact]
    public void CorrectAverageCostAndRebuild()
    {
        var correct = new CorrectAverageCostCommand(Id, 1.23456m, "fix");
        Check(new CorrectAverageCostCommandValidator(), correct,
        [
            (correct with { ProductId = Guid.Empty }, nameof(CorrectAverageCostCommand.ProductId), ValidationCodes.Required),
            (correct with { NewAverageCost = -0.0001m }, nameof(CorrectAverageCostCommand.NewAverageCost), InventoryErrors.InvalidUnitCost),
            (correct with { Reason = "ab" }, nameof(CorrectAverageCostCommand.Reason), InventoryErrors.CorrectionReasonInvalid),
            (correct with { Reason = "  ab  " }, nameof(CorrectAverageCostCommand.Reason), InventoryErrors.CorrectionReasonInvalid),
            (correct with { Reason = new string('r', 201) }, nameof(CorrectAverageCostCommand.Reason), InventoryErrors.CorrectionReasonInvalid),
        ]);

        var rebuild = new RebuildInventoryCacheCommand([Id]);
        Check(new RebuildInventoryCacheCommandValidator(), rebuild,
        [
            (rebuild with { ProductIds = [Id, Guid.Empty] }, nameof(RebuildInventoryCacheCommand.ProductIds), ValidationCodes.Required),
            (rebuild with { ProductIds = [.. Enumerable.Range(0, 10_001).Select(_ => Guid.CreateVersion7())] }, nameof(RebuildInventoryCacheCommand.ProductIds), ValidationCodes.OutOfRange),
        ]);
        Errors(new RebuildInventoryCacheCommandValidator(), new RebuildInventoryCacheCommand()).ShouldBeEmpty();
    }

    [Fact]
    public void InventoryQueries()
    {
        var levels = new GetStockLevelsQuery();
        Check(new GetStockLevelsQueryValidator(), levels,
        [
            (levels with { Page = 0 }, nameof(GetStockLevelsQuery.Page), ValidationCodes.OutOfRange),
            (levels with { PageSize = 201 }, nameof(GetStockLevelsQuery.PageSize), ValidationCodes.OutOfRange),
        ]);

        var low = new GetLowStockQuery();
        Check(new GetLowStockQueryValidator(), low, [(low with { Limit = 0 }, nameof(GetLowStockQuery.Limit), ValidationCodes.OutOfRange)]);

        var from = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
        var movements = new GetStockMovementsQuery(From: from, To: from.AddDays(1), Types: [StockMovementType.Sale]);
        Check(new GetStockMovementsQueryValidator(), movements,
        [
            (movements with { Page = -1 }, nameof(GetStockMovementsQuery.Page), ValidationCodes.OutOfRange),
            (movements with { PageSize = 0 }, nameof(GetStockMovementsQuery.PageSize), ValidationCodes.OutOfRange),
            (movements with { To = from }, nameof(GetStockMovementsQuery.To), ValidationCodes.OutOfRange),
            (movements with { Types = [(StockMovementType)77] }, nameof(GetStockMovementsQuery.Types), ValidationCodes.InvalidOption),
        ]);
    }

    /// <summary>The valid baseline has no errors; every case has exactly the expected field and code.</summary>
    private static void Check<T>(IValidator<T> validator, T valid, IReadOnlyList<(T Input, string Field, string Code)> cases)
    {
        Errors(validator, valid).ShouldBeEmpty($"baseline {typeof(T).Name} must be valid");
        var mismatches = new List<string>();
        foreach (var (input, field, code) in cases)
        {
            var errors = Errors(validator, input);
            if (errors.Count != 1 || !errors.TryGetValue(field, out var codes) || !codes.SequenceEqual([code]))
            {
                mismatches.Add($"{input}: expected {field}={code}, got {string.Join("; ", errors.Select(pair => $"{pair.Key}={string.Join(",", pair.Value)}"))}");
            }
        }

        mismatches.ShouldBeEmpty();
    }

    private static IReadOnlyDictionary<string, string[]> Errors<T>(IValidator<T> validator, T input)
    {
        var errors = new ValidationErrors();
        validator.Validate(input, errors);
        return errors.ToDictionary();
    }
}
