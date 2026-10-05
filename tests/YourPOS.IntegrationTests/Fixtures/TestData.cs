using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Partners;
using YourPOS.Domain.Sales;

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>
/// Business data written through the real ports as <c>yourpos_app</c> (so every seed also exercises the grants). Each
/// helper runs in its own scope and commits.
/// </summary>
public static class TestData
{
    public const string PasswordHash = "$argon2id$v=19$m=65536,t=3,p=1$dGVzdHNhbHQ$dGVzdGhhc2g";

    public static DateTimeOffset Now(this IServiceProvider services) => services.GetRequiredService<IClock>().UtcNow;

    public static async Task<User> AddUserAsync(this IServiceProvider services, string username, Guid roleId, string? language = null)
    {
        await using var scope = services.Scope();
        var user = User.Create(Username.Parse(username), username, PasswordHash, roleId, language, services.Now());
        scope.Context.Users.Add(user);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        return user;
    }

    public static Task<User> AddOwnerAsync(this IServiceProvider services, string username = "owner")
        => services.AddUserAsync(username, SystemRoles.OwnerId);

    public static async Task<Category> AddCategoryAsync(this IServiceProvider services, string name = "General")
    {
        await using var scope = services.Scope();
        var category = Category.Create(name, services.Now());
        scope.Context.Categories.Add(category);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        return category;
    }

    /// <summary>A product and its zero-stock inventory row, created together (DATABASE.md §3.2).</summary>
    public static async Task<Product> AddProductAsync(
        this IServiceProvider services, string name, decimal price = 5m, string? sku = null, params string[] barcodes)
    {
        await using var scope = services.Scope();
        var now = services.Now();
        var product = Product.Create(name, sku is null ? null : Sku.Parse(sku), null, SaleUnit.Each, new Money(price), new Percentage(0m), null, now);
        foreach (var code in barcodes)
        {
            product.AddBarcode(BarcodeValue.Parse(code), now).IsSuccess.ShouldBeTrue();
        }

        scope.Products.Add(product);
        scope.Inventory.Add(InventoryItem.Create(product.Id, now));
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        return product;
    }

    /// <summary>INITIAL_STOCK through the locked repository path (DATABASE.md §7.2).</summary>
    public static async Task<StockMovement> AddInitialStockAsync(this IServiceProvider services, Guid productId, Guid userId, decimal quantity, decimal unitCost = 2m)
    {
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var item = (await scope.Inventory.GetForUpdateAsync([productId], Ct)).Single();
        var movement = item.Apply(StockMovementType.InitialStock, new Quantity(quantity), new Money(unitCost), StockMovementSource.None, userId, null, false, services.Now()).Value;
        scope.Inventory.AddMovement(movement);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
        return movement;
    }

    public static async Task<CashSession> OpenSessionAsync(this IServiceProvider services, Guid userId, decimal openingAmount = 100m)
    {
        await using var scope = services.Scope();
        var session = CashSession.Open(userId, new Money(openingAmount), services.Now()).Value;
        scope.CashSessions.Add(session);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        return session;
    }

    public static async Task<ExpenseCategory> AddExpenseCategoryAsync(this IServiceProvider services, string name = "Utilities")
    {
        await using var scope = services.Scope();
        var category = ExpenseCategory.Create(name, services.Now());
        scope.Context.ExpenseCategories.Add(category);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        return category;
    }

    public static async Task<Supplier> AddSupplierAsync(this IServiceProvider services, string name)
    {
        await using var scope = services.Scope();
        var supplier = Supplier.Create(name, null, null, null, services.Now());
        scope.Context.Suppliers.Add(supplier);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        return supplier;
    }

    /// <summary>Owner, session, two stocked products: the usual starting point of a checkout scenario.</summary>
    public static async Task<Store> SeedStoreAsync(this IServiceProvider services, decimal stock = 10m)
    {
        var owner = await services.AddOwnerAsync();
        var first = await services.AddProductAsync("Product A", 5m);
        var second = await services.AddProductAsync("Product B", 3m);
        await services.AddInitialStockAsync(first.Id, owner.Id, stock);
        await services.AddInitialStockAsync(second.Id, owner.Id, stock);
        var session = await services.OpenSessionAsync(owner.Id);
        return new Store(owner, session, first, second);
    }

    public static AuditEntry Audit(string eventType, Guid? entityId = null, IReadOnlyDictionary<string, object?>? metadata = null)
        => new(eventType, entityId is null ? null : "Test", entityId?.ToString(), metadata ?? new Dictionary<string, object?>());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}

public sealed record Store(User Owner, CashSession Session, Product ProductA, Product ProductB);

/// <summary>A line of a <see cref="SaleScenario"/>.</summary>
public sealed record SaleLine(Guid ProductId, decimal Quantity);

/// <summary>Hooks to observe or break a <see cref="SaleScenario"/> at defined points.</summary>
public sealed class SaleHooks
{
    public Func<Task>? AfterSessionLock { get; init; }

    public Func<Task>? AfterInventoryLock { get; init; }

    public Func<Task>? BeforeCommit { get; init; }
}

/// <summary>
/// The CompleteSale unit of work exactly in the D2/U2 order (DATABASE.md §9): open session FOR UPDATE → inventory rows
/// FOR UPDATE (ascending product_id) → read products → allocate the SALE number (counter locked last) →
/// <see cref="Sale.Complete"/> + <see cref="InventoryItem.Apply"/> per line → delete the checkout draft → stage audit →
/// one SaveChanges → COMMIT. Pricing is trivial (unit price × quantity, no discount or tax): pricing policies are a
/// later phase.
/// </summary>
public static class SaleScenario
{
    public static async Task<Sale> CompleteAsync(
        IServiceProvider services, Guid cashierId, IReadOnlyList<SaleLine> lines, Guid? cartId = null, SaleHooks? hooks = null)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(ct);

        var session = await scope.CashSessions.GetOpenForUpdateAsync(ct) ?? throw new InvalidOperationException("No open cash session.");
        if (hooks?.AfterSessionLock is { } afterSession)
        {
            await afterSession();
        }

        var productIds = lines.Select(line => line.ProductId).ToArray();
        var items = (await scope.Inventory.GetForUpdateAsync(productIds, ct)).ToDictionary(item => item.ProductId);
        if (hooks?.AfterInventoryLock is { } afterInventory)
        {
            await afterInventory();
        }

        var products = (await scope.Products.GetManyAsync(productIds, ct)).ToDictionary(product => product.Id);
        var number = await scope.Numbers.NextAsync(Domain.Documents.DocumentKind.Sale, ct);
        var now = services.Now();

        var specs = lines.Select((line, index) =>
        {
            var product = products[line.ProductId];
            var subtotal = new Money(product.SalePrice.Amount * line.Quantity);
            return new SaleLineSpec(index + 1, product.Id, product.Name, product.SaleUnit, new Quantity(line.Quantity), product.SalePrice,
                subtotal, Money.Zero, new Percentage(0m), Money.Zero, subtotal, product.AverageCost);
        }).ToList();
        var total = Money.Sum(specs.Select(spec => spec.LineTotal));
        PaymentSpec[] payments = total.IsZero ? [] : [new PaymentSpec(PaymentMethod.Cash, total, total + new Money(1m))];

        var sale = Sale.Complete(cartId ?? Guid.CreateVersion7(), number, session.Id, cashierId, null, true, specs, payments,
            DateOnly.FromDateTime(now.UtcDateTime), now).Value;
        scope.Sales.Add(sale);

        foreach (var item in sale.Items)
        {
            var movement = items[item.ProductId].Apply(StockMovementType.Sale, new Quantity(-item.Quantity.Value), item.UnitCost,
                StockMovementSource.ForSaleItem(item.Id), cashierId, null, true, now).Value;
            scope.Inventory.AddMovement(movement);
        }

        scope.Drafts.Delete();
        scope.Audit.Stage(new AuditEntry("sale.completed", "Sale", sale.Id.ToString(), new Dictionary<string, object?>
        {
            ["saleNumber"] = number,
            ["total"] = sale.Total,
        }));

        await scope.UnitOfWork.SaveChangesAsync(ct);
        if (hooks?.BeforeCommit is { } beforeCommit)
        {
            await beforeCommit();
        }

        await transaction.CommitAsync(ct);
        return sale;
    }
}
