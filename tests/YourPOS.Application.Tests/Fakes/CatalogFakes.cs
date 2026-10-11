using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes.Identity;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Tests.Fakes;

/// <summary>In-memory stand-ins for the Phase 5 catalog and inventory ports (registered by <see cref="CatalogFakeRegistration"/>).</summary>
public static class CatalogFakeRegistration
{
    /// <summary>
    /// Registers every catalog/inventory fake as a singleton plus its port. <see cref="IAuditTrail"/> is scoped: like the
    /// real <c>AuditRecordFactory</c> it fills the approver from the dispatch's consumed override/step-up grant.
    /// </summary>
    public static IServiceCollection AddCatalogFakes(this IServiceCollection services)
    {
        services.AddSingleton<CatalogCallLog>();
        services.AddSingleton<FakeProductRepository>();
        services.AddSingleton<IProductRepository>(sp => sp.GetRequiredService<FakeProductRepository>());
        services.AddSingleton<FakeCategoryRepository>();
        services.AddSingleton<ICategoryRepository>(sp => sp.GetRequiredService<FakeCategoryRepository>());
        services.AddSingleton<FakeInventoryRepository>();
        services.AddSingleton<IInventoryRepository>(sp => sp.GetRequiredService<FakeInventoryRepository>());
        services.AddSingleton<FakeCatalogQueries>();
        services.AddSingleton<ICatalogQueries>(sp => sp.GetRequiredService<FakeCatalogQueries>());
        services.AddSingleton<FakeInventoryQueries>();
        services.AddSingleton<IInventoryQueries>(sp => sp.GetRequiredService<FakeInventoryQueries>());
        services.AddSingleton<FakeStoreSettings>();
        services.AddSingleton<IStoreSettings>(sp => sp.GetRequiredService<FakeStoreSettings>());
        services.AddSingleton<FakeDatabaseIntegrityCheck>();
        services.AddSingleton<IDatabaseIntegrityCheck>(sp => sp.GetRequiredService<FakeDatabaseIntegrityCheck>());
        services.AddScoped<IAuditTrail>(sp => new ScopedAuditTrail(
            sp.GetRequiredService<RecordingAuditTrail>(), sp.GetRequiredService<IAuthorizationContext>()));
        return services;
    }

    private sealed class ScopedAuditTrail(RecordingAuditTrail store, IAuthorizationContext authorization) : IAuditTrail
    {
        public void Stage(AuditEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);
            store.Stage(entry with { ApproverUserId = entry.ApproverUserId ?? authorization.ConsumedOverride?.ApproverUserId });
        }
    }
}

/// <summary>Ordered record of repository calls, used to prove "lock before load" (ARCHITECTURE §8 B6, P5-4).</summary>
public sealed class CatalogCallLog
{
    public const string InventoryLock = "Inventory.GetForUpdate";
    public const string ProductGet = "Product.Get";
    public const string ProductGetMany = "Product.GetMany";

    private readonly Lock _gate = new();
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    public void Record(string call)
    {
        lock (_gate)
        {
            _calls.Add(call);
        }
    }
}

public sealed class FakeProductRepository(CatalogCallLog log) : IProductRepository
{
    private readonly CatalogCallLog _log = log;
    private readonly Dictionary<Guid, Product> _products = [];

    public List<Product> Added { get; } = [];

    public List<Sku> SkuChecks { get; } = [];

    public IReadOnlyCollection<Product> All => _products.Values;

    public void Seed(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        _products[product.Id] = product;
    }

    public Product Get(Guid id) => _products[id];

    public Task<Product?> GetAsync(Guid id, CancellationToken ct)
    {
        _log.Record(CatalogCallLog.ProductGet);
        return Task.FromResult(_products.GetValueOrDefault(id));
    }

    public Task<IReadOnlyList<Product>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        _log.Record(CatalogCallLog.ProductGetMany);
        IReadOnlyList<Product> found = [.. ids.Distinct().Where(_products.ContainsKey).Select(id => _products[id])];
        return Task.FromResult(found);
    }

    public Task<bool> SkuExistsAsync(Sku sku, Guid? excludingId, CancellationToken ct)
    {
        SkuChecks.Add(sku);
        return Task.FromResult(_products.Values.Any(product =>
            product.Id != excludingId
            && product.Sku is { } existing
            && string.Equals(existing.Value, sku.Value, StringComparison.OrdinalIgnoreCase)));
    }

    public Task<bool> BarcodeExistsAsync(BarcodeValue value, CancellationToken ct)
        => Task.FromResult(_products.Values.Any(product => product.Barcodes.Any(barcode => barcode.Code == value)));

    public void Add(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        Added.Add(product);
        _products[product.Id] = product;
    }
}

public sealed class FakeCategoryRepository : ICategoryRepository
{
    private readonly Dictionary<Guid, Category> _categories = [];

    public List<Category> Added { get; } = [];

    /// <summary>The names passed to <see cref="NameExistsAsync"/> (to prove the handler trims).</summary>
    public List<(string Name, Guid? ExcludingId)> NameChecks { get; } = [];

    public void Seed(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);
        _categories[category.Id] = category;
    }

    public Category Get(Guid id) => _categories[id];

    public Task<Category?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(_categories.GetValueOrDefault(id));

    /// <summary>Emulates <c>ux_categories_name_ci</c>: lower(trimmed name), excluding the edited category.</summary>
    public Task<bool> NameExistsAsync(string name, Guid? excludingId, CancellationToken ct)
    {
        NameChecks.Add((name, excludingId));
        return Task.FromResult(_categories.Values.Any(category =>
            category.Id != excludingId
            && string.Equals(category.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)));
    }

    public void Add(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);
        Added.Add(category);
        _categories[category.Id] = category;
    }
}

public sealed class FakeInventoryRepository(CatalogCallLog log) : IInventoryRepository
{
    private readonly CatalogCallLog _log = log;
    private readonly Dictionary<Guid, InventoryItem> _items = [];
    private readonly HashSet<Guid> _withHistory = [];

    public List<InventoryItem> Added { get; } = [];

    public List<StockMovement> Movements { get; } = [];

    /// <summary>Σ quantity_change per product returned by <see cref="GetLedgerQuantitiesAsync"/> (missing → 0).</summary>
    public Dictionary<Guid, decimal> Ledger { get; } = [];

    public List<Guid> LockedIds { get; } = [];

    public void Seed(InventoryItem item, bool hasMovements = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        _items[item.ProductId] = item;
        if (hasMovements)
        {
            _withHistory.Add(item.ProductId);
        }
    }

    public InventoryItem Get(Guid productId) => _items[productId];

    public Task<IReadOnlyList<InventoryItem>> GetForUpdateAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        _log.Record(CatalogCallLog.InventoryLock);
        var ordered = productIds.Distinct().Order().ToList();
        LockedIds.AddRange(ordered);
        IReadOnlyList<InventoryItem> found = [.. ordered.Where(_items.ContainsKey).Select(id => _items[id])];
        return Task.FromResult(found);
    }

    public Task<bool> HasMovementsAsync(Guid productId, CancellationToken ct)
        => Task.FromResult(_withHistory.Contains(productId) || Movements.Any(movement => movement.ProductId == productId));

    public Task<IReadOnlyDictionary<Guid, decimal>> GetLedgerQuantitiesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        IReadOnlyDictionary<Guid, decimal> sums = productIds.Distinct().ToDictionary(id => id, id => Ledger.GetValueOrDefault(id));
        return Task.FromResult(sums);
    }

    public void Add(InventoryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        Added.Add(item);
        _items[item.ProductId] = item;
    }

    public void AddMovement(StockMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        Movements.Add(movement);
    }
}

/// <summary>Records the <c>includeCost</c> flag and returns rows whose cost is present only when it was true (like Infrastructure).</summary>
public sealed class FakeCatalogQueries : ICatalogQueries
{
    public const decimal AverageCost = 7.25m;

    public List<bool> IncludeCostCalls { get; } = [];

    public List<Quantity> DefaultMinStocks { get; } = [];

    public List<string> NormalizedTerms { get; } = [];

    public ListProductsQuery? LastListQuery { get; private set; }

    public ProductLookupDto? BarcodeResult { get; set; }

    public bool DetailsExist { get; set; } = true;

    public Task<ProductLookupDto?> FindByBarcodeAsync(BarcodeValue code, CancellationToken ct) => Task.FromResult(BarcodeResult);

    public Task<IReadOnlyList<ProductSummaryDto>> SearchAsync(
        string normalizedTerm, string rawTerm, bool includeInactive, int limit, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        NormalizedTerms.Add(normalizedTerm);
        Record(defaultMinStock, includeCost);
        IReadOnlyList<ProductSummaryDto> rows = [Summary(includeCost)];
        return Task.FromResult(rows);
    }

    public Task<ProductDetailsDto?> GetDetailsAsync(Guid productId, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        Record(defaultMinStock, includeCost);
        var details = DetailsExist
            ? new ProductDetailsDto(
                productId, "Water", null, null, null, SaleUnit.Each, 1m, 0m, null, defaultMinStock.Value, true, 3m, true,
                includeCost ? AverageCost : null, [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)
            : null;
        return Task.FromResult(details);
    }

    public Task<PagedResult<ProductSummaryDto>> ListAsync(ListProductsQuery query, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        LastListQuery = query;
        Record(defaultMinStock, includeCost);
        return Task.FromResult(new PagedResult<ProductSummaryDto>([Summary(includeCost)], 1, query.Page, query.PageSize));
    }

    public Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(bool includeInactive, CancellationToken ct)
    {
        IReadOnlyList<CategoryDto> rows = [new CategoryDto(Guid.CreateVersion7(), "Drinks", true, 1)];
        return Task.FromResult(rows);
    }

    private void Record(Quantity defaultMinStock, bool includeCost)
    {
        IncludeCostCalls.Add(includeCost);
        DefaultMinStocks.Add(defaultMinStock);
    }

    private static ProductSummaryDto Summary(bool includeCost)
        => new(Guid.CreateVersion7(), "Water", null, null, null, SaleUnit.Each, 1m, 0m, true, 3m, 5m, true, includeCost ? AverageCost : null);
}

/// <summary>Records the <c>includeCost</c> flag and returns rows whose cost/value is present only when it was true.</summary>
public sealed class FakeInventoryQueries : IInventoryQueries
{
    public const decimal AverageCost = 2.5m;

    public List<bool> IncludeCostCalls { get; } = [];

    public GetStockLevelsQuery? LastStockLevelsQuery { get; private set; }

    public Task<PagedResult<StockLevelDto>> GetStockLevelsAsync(GetStockLevelsQuery query, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        LastStockLevelsQuery = query;
        IncludeCostCalls.Add(includeCost);
        return Task.FromResult(new PagedResult<StockLevelDto>([Level(includeCost)], 1, query.Page, query.PageSize));
    }

    public Task<PagedResult<StockMovementDto>> GetMovementsAsync(GetStockMovementsQuery query, bool includeCost, CancellationToken ct)
    {
        IncludeCostCalls.Add(includeCost);
        var row = new StockMovementDto(
            Guid.CreateVersion7(), 1, Guid.CreateVersion7(), "Water", StockMovementType.Adjustment, 2m, 2m,
            includeCost ? AverageCost : null, "count", null, null, null, Guid.CreateVersion7(), "owner", DateTimeOffset.UnixEpoch);
        return Task.FromResult(new PagedResult<StockMovementDto>([row], 1, query.Page, query.PageSize));
    }

    public Task<IReadOnlyList<StockLevelDto>> GetLowStockAsync(int limit, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        IncludeCostCalls.Add(includeCost);
        IReadOnlyList<StockLevelDto> rows = [Level(includeCost)];
        return Task.FromResult(rows);
    }

    private static StockLevelDto Level(bool includeCost)
        => new(Guid.CreateVersion7(), "Water", null, null, true, 4m, 5m, true, includeCost ? AverageCost : null, includeCost ? 4m * AverageCost : null);
}

public sealed class FakeStoreSettings : IStoreSettings
{
    public InventoryDefaults Inventory { get; set; } = InventoryDefaults.Seeded;

    public TaxDefaults Tax { get; set; } = TaxDefaults.Seeded;

    public Task<InventoryDefaults> GetInventoryDefaultsAsync(CancellationToken ct) => Task.FromResult(Inventory);

    public Task<TaxDefaults> GetTaxDefaultsAsync(CancellationToken ct) => Task.FromResult(Tax);
}

public sealed class FakeDatabaseIntegrityCheck : IDatabaseIntegrityCheck
{
    public List<InventoryDiscrepancy> InventoryDiscrepancies { get; } = [];

    public Task<IReadOnlyList<DocumentNumberReconciliation>> ReconcileDocumentNumbersAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<DocumentNumberReconciliation>>([]);

    public Task<IReadOnlyList<InventoryDiscrepancy>> FindInventoryDiscrepanciesAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<InventoryDiscrepancy>>([.. InventoryDiscrepancies]);

    public Task<IReadOnlyList<PaymentBalanceDiscrepancy>> FindPaymentBalanceDiscrepanciesAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PaymentBalanceDiscrepancy>>([]);

    public Task<IReadOnlyList<OverReturnDiscrepancy>> FindOverReturnsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<OverReturnDiscrepancy>>([]);

    public Task<DatabaseIntegrityReport> RunAsync(CancellationToken ct)
        => Task.FromResult(new DatabaseIntegrityReport([], [.. InventoryDiscrepancies], [], []));
}

/// <summary>Builders for seeded domain objects (products with stock and an average cost).</summary>
public static class CatalogTestData
{
    public static readonly DateTimeOffset SeedTime = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);

    private static readonly Guid SeedUser = Guid.CreateVersion7();

    public static Product Product(
        string name = "Water 1L",
        string? sku = null,
        Guid? categoryId = null,
        SaleUnit saleUnit = SaleUnit.Each,
        decimal salePrice = 1.5m,
        decimal averageCost = 0m,
        params string[] barcodes)
    {
        var product = Domain.Catalog.Product.Create(
            name, sku is null ? null : Sku.Parse(sku), categoryId, saleUnit, new Money(salePrice), Percentage.Zero, null, SeedTime);
        foreach (var code in barcodes)
        {
            product.AddBarcode(BarcodeValue.Parse(code), SeedTime).IsSuccess.ShouldBeTrue();
        }

        if (averageCost != 0m)
        {
            product.FoldIntoAverageCost(Quantity.Zero, new Quantity(1m), new Money(averageCost), SeedTime);
        }

        return product;
    }

    /// <summary>A stock row at <paramref name="onHand"/> (reached by a seed movement that is NOT added to any repository).</summary>
    public static InventoryItem Stock(Guid productId, decimal onHand)
    {
        var item = InventoryItem.Create(productId, SeedTime);
        if (onHand > 0m)
        {
            item.Apply(StockMovementType.Adjustment, new Quantity(onHand), Money.Zero, StockMovementSource.None, SeedUser, "seed", false, SeedTime)
                .IsSuccess.ShouldBeTrue();
        }
        else if (onHand < 0m)
        {
            item.Apply(StockMovementType.Sale, new Quantity(onHand), Money.Zero, StockMovementSource.ForSaleItem(Guid.CreateVersion7()), SeedUser, null, true, SeedTime)
                .IsSuccess.ShouldBeTrue();
        }

        return item;
    }

    public static Category Category(string name = "Drinks", bool active = true)
    {
        var category = Domain.Catalog.Category.Create(name, SeedTime);
        if (!active)
        {
            category.Deactivate(SeedTime);
        }

        return category;
    }
}

/// <summary>A seeded product (with one barcode and a stock row) and an active category.</summary>
public sealed record CatalogScenario(Product Product, InventoryItem Item, Category Category);

/// <summary>Sign-in by role, override/step-up grants and catalog seeding over <see cref="PipelineHarness"/>.</summary>
public static class CatalogHarnessExtensions
{
    public const string SeededBarcode = "5000111";

    /// <summary>Signs in with the default permission set of <paramref name="role"/> (SECURITY.md §7.2).</summary>
    public static Guid SignInAs(this PipelineHarness harness, SystemRole role)
    {
        ArgumentNullException.ThrowIfNull(harness);
        return harness.SignIn([.. PermissionCatalog.DefaultPermissionsFor(role)]);
    }

    /// <summary>A step-up grant for <typeparamref name="TCommand"/>: the user re-entered their own password (approver == requester). Returns the grant id to put on the command.</summary>
    public static Guid GrantStepUp<TCommand>(this PipelineHarness harness, Guid userId, string permission)
        => harness.AddGrant(OverrideGrantKind.StepUp, typeof(TCommand).Name, userId, userId, permission);

    /// <summary>A manager-override grant for <typeparamref name="TCommand"/> (approver differs from the requester).</summary>
    public static Guid GrantOverride<TCommand>(this PipelineHarness harness, Guid requesterId, Guid approverId, string permission)
        => harness.AddGrant(OverrideGrantKind.Override, typeof(TCommand).Name, requesterId, approverId, permission);

    /// <summary>Grants by request type name (for tests that build commands in a table).</summary>
    public static Guid GrantForName(this PipelineHarness harness, string requestName, OverrideGrantKind kind, Guid requesterId, Guid approverId, string permission)
        => harness.AddGrant(kind, requestName, requesterId, approverId, permission);

    private static Guid AddGrant(this PipelineHarness harness, OverrideGrantKind kind, string requestName, Guid requesterId, Guid approverId, string permission)
    {
        ArgumentNullException.ThrowIfNull(harness);
        var id = Guid.CreateVersion7();
        harness.Services.GetRequiredService<IOverrideGrantStore>().Add(new OverrideGrant(
            id, kind, permission, requestName, requesterId, approverId, harness.Clock.UtcNow.AddSeconds(60)));
        return id;
    }

    /// <summary>Seeds a product and its stock row; returns both.</summary>
    public static (Product Product, InventoryItem Item) SeedProduct(
        this PipelineHarness harness,
        decimal onHand = 0m,
        decimal averageCost = 0m,
        SaleUnit saleUnit = SaleUnit.Each,
        string? sku = null,
        bool hasMovements = false,
        params string[] barcodes)
    {
        ArgumentNullException.ThrowIfNull(harness);
        var product = CatalogTestData.Product(sku: sku, saleUnit: saleUnit, averageCost: averageCost, barcodes: barcodes);
        var item = CatalogTestData.Stock(product.Id, onHand);
        harness.Products.Seed(product);
        harness.Inventory.Seed(item, hasMovements);
        return (product, item);
    }

    public static Category SeedCategory(this PipelineHarness harness, string name = "Drinks", bool active = true)
    {
        ArgumentNullException.ThrowIfNull(harness);
        var category = CatalogTestData.Category(name, active);
        harness.Categories.Seed(category);
        return category;
    }

    /// <summary>The standard scenario: a product with 10 on hand at average 4, barcode <see cref="SeededBarcode"/>, and a category.</summary>
    public static CatalogScenario SeedScenario(this PipelineHarness harness)
    {
        var (product, item) = harness.SeedProduct(onHand: 10m, averageCost: 4m, sku: "WAT-1", hasMovements: true, barcodes: [SeededBarcode]);
        return new CatalogScenario(product, item, harness.SeedCategory());
    }
}
