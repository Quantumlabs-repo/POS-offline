using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Inventory;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Tests.Identity;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Catalog;

/// <summary>Fixtures for the Phase 5 Presentation tests: a scripted dispatcher over the shell harness plus DTO builders.</summary>
internal sealed class CatalogHarness : IDisposable
{
    public static readonly string[] OwnerPermissions =
    [
        PermissionCodes.ProductsView, PermissionCodes.ProductsManage, PermissionCodes.CategoriesManage,
        PermissionCodes.InventoryView, PermissionCodes.InventoryAdjust, PermissionCodes.InventoryCostCorrect,
    ];

    public CatalogHarness()
    {
        Identity = new IdentityHarness();
        SignIn(OwnerPermissions);
        Dispatcher.OnQuery<ListCategoriesQuery, IReadOnlyList<CategoryDto>>(_ => Result.Success<IReadOnlyList<CategoryDto>>(Categories));
        Dispatcher.OnQuery<ListProductsQuery, PagedResult<ProductSummaryDto>>(query => Result.Success(Page(Products, query.Page, query.PageSize)));
        Stock = new StockAdjustmentLauncher(Dispatcher, Shell.Dialogs, Errors, Shell.Status, Shell.Localization);
    }

    public IdentityHarness Identity { get; }

    public ShellHarness Shell => Identity.Shell;

    public FakeDispatcher Dispatcher => Shell.Dispatcher;

    public YourPOS.Presentation.Errors.ErrorPresenter Errors => Identity.Errors;

    public StockAdjustmentLauncher Stock { get; }

    public List<CategoryDto> Categories { get; } =
    [
        new(Guid.NewGuid(), "Drinks", true, 2),
        new(Guid.NewGuid(), "Snacks", false, 0),
    ];

    public List<ProductSummaryDto> Products { get; } = [];

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void SignIn(params string[] permissions) => Shell.SignIn(permissions);

    public static PagedResult<ProductSummaryDto> Page(IReadOnlyList<ProductSummaryDto> all, int page, int size)
        => new([.. all.Skip((page - 1) * size).Take(size)], all.Count, page, size);

    public static ProductSummaryDto Summary(
        string name = "Water 1L",
        decimal onHand = 10m,
        bool active = true,
        bool low = false,
        SaleUnit unit = SaleUnit.Each,
        decimal? cost = 0.5m,
        Guid? id = null)
        => new(id ?? Guid.NewGuid(), name, "WAT-1", null, "Drinks", unit, 1.5m, 11m, active, onHand, 5m, low, cost);

    public static ProductDetailsDto Details(
        Guid? id = null,
        decimal onHand = 10m,
        bool hasMovements = true,
        decimal? averageCost = 0.5m,
        IReadOnlyList<string>? barcodes = null,
        Guid? categoryId = null,
        SaleUnit unit = SaleUnit.Each)
        => new(id ?? Guid.NewGuid(), "Water 1L", "WAT-1", categoryId, categoryId is null ? null : "Drinks", unit, 1.5m, 11m, 4m, 4m, true, onHand, hasMovements, averageCost, barcodes ?? ["5000111"], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    public static StockLevelDto Level(string name = "Water 1L", decimal onHand = 10m, bool low = false, decimal? cost = 2m)
        => new(Guid.NewGuid(), name, "WAT-1", "Drinks", true, onHand, 5m, low, cost, cost * onHand);

    public static StockMovementDto Movement(StockMovementType type = StockMovementType.Adjustment, decimal change = 5m, decimal? unitCost = 2m, long seq = 1)
        => new(Guid.NewGuid(), seq, Guid.NewGuid(), "Water 1L", type, change, 15m, unitCost, "count", null, null, null, Guid.NewGuid(), "manager", new DateTimeOffset(2026, 10, 1, 9, 30, 0, TimeSpan.Zero));

    public static Result<TValue> Ok<TValue>(TValue value) => Result.Success(value);

    public void Dispose() => Identity.Dispose();
}
