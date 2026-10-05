using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Inventory;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Interceptors;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Tests.Persistence;

public sealed class ImmutableEntityInterceptorTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.CreateVersion7();

    private readonly PosDbContext _context = OfflineContext.Create();

    public void Dispose() => _context.Dispose();

    [Theory]
    [InlineData(EntityState.Modified)]
    [InlineData(EntityState.Deleted)]
    public void Append_only_history_cannot_be_modified_or_deleted(EntityState state)
    {
        var movement = NewMovement();
        _context.Attach(movement);
        _context.Entry(movement).State = state;

        Should.Throw<InvalidOperationException>(() => ImmutableEntityInterceptor.Validate(_context)).Message.ShouldContain("append-only");
    }

    [Fact]
    public void Audit_rows_are_append_only()
    {
        var record = new AuditLogRecord { Id = Guid.CreateVersion7(), EventType = "sale.completed", Outcome = AuditOutcome.Success, OccurredAt = Now };
        _context.Attach(record);
        record.EventType = "sale.refunded";

        Should.Throw<InvalidOperationException>(() => ImmutableEntityInterceptor.Validate(_context));
    }

    [Fact]
    public void Master_data_may_change_but_is_never_deleted()
    {
        var category = Category.Create("Drinks", Now);
        _context.Attach(category);

        category.Rename("Beverages", Now.AddMinutes(1));
        Should.NotThrow(() => ImmutableEntityInterceptor.Validate(_context));

        _context.Entry(category).State = EntityState.Deleted;
        Should.Throw<InvalidOperationException>(() => ImmutableEntityInterceptor.Validate(_context)).Message.ShouldContain("never deleted");
    }

    [Fact]
    public void Removing_a_barcode_from_the_product_aggregate_deletes_only_that_row()
    {
        var product = Product.Create("Cola", null, null, SaleUnit.Each, new Money(1.5m), Percentage.Zero, null, Now);
        product.AddBarcode(BarcodeValue.Parse("5449000000996"), Now).IsSuccess.ShouldBeTrue();
        _context.Attach(product);
        var barcode = product.Barcodes.Single();

        product.RemoveBarcode(barcode.Code, Now.AddMinutes(1)).IsSuccess.ShouldBeTrue();

        Should.NotThrow(() => ImmutableEntityInterceptor.Validate(_context));
        _context.Entry(barcode).State.ShouldBe(EntityState.Deleted);
        _context.Entry(product).State.ShouldBe(EntityState.Modified);
    }

    [Fact]
    public void An_expense_may_be_voided_once_and_nothing_else_changes()
    {
        var expense = NewExpense();
        _context.Attach(expense);

        expense.Void("Duplicate entry", UserId, Now.AddMinutes(5)).IsSuccess.ShouldBeTrue();
        Should.NotThrow(() => ImmutableEntityInterceptor.Validate(_context));

        using var other = OfflineContext.Create();
        var changed = NewExpense();
        other.Attach(changed);
        other.Entry(changed).Property(nameof(Expense.Notes)).CurrentValue = "edited";
        Should.Throw<InvalidOperationException>(() => ImmutableEntityInterceptor.Validate(other)).Message.ShouldContain("Notes");
    }

    [Fact]
    public void A_voided_expense_cannot_change_again()
    {
        var expense = NewExpense();
        expense.Void("Duplicate entry", UserId, Now.AddMinutes(5)).IsSuccess.ShouldBeTrue();
        _context.Attach(expense);

        _context.Entry(expense).Property(nameof(Expense.VoidReason)).CurrentValue = "Another reason";

        Should.Throw<InvalidOperationException>(() => ImmutableEntityInterceptor.Validate(_context)).Message.ShouldContain("already voided");
    }

    [Fact]
    public void An_open_cash_session_may_close_but_a_closed_one_is_frozen()
    {
        var session = CashSession.Open(UserId, new Money(100m), Now).Value;
        _context.Attach(session);

        session.Close(new Money(150m), new Money(150m), null, UserId, Now.AddHours(8)).IsSuccess.ShouldBeTrue();
        Should.NotThrow(() => ImmutableEntityInterceptor.Validate(_context));

        using var other = OfflineContext.Create();
        var closed = CashSession.Open(UserId, new Money(100m), Now).Value;
        closed.Close(new Money(100m), new Money(90m), "short", UserId, Now.AddHours(8)).IsSuccess.ShouldBeTrue();
        other.Attach(closed);
        other.Entry(closed).Property(nameof(CashSession.ClosingNote)).CurrentValue = "rewritten";
        Should.Throw<InvalidOperationException>(() => ImmutableEntityInterceptor.Validate(other)).Message.ShouldContain("closed");
    }

    [Fact]
    public void Opening_fields_of_a_cash_session_are_immutable()
    {
        var session = CashSession.Open(UserId, new Money(100m), Now).Value;
        _context.Attach(session);

        _context.Entry(session).Property(nameof(CashSession.OpeningAmount)).CurrentValue = new Money(50m);

        Should.Throw<InvalidOperationException>(() => ImmutableEntityInterceptor.Validate(_context)).Message.ShouldContain("OpeningAmount");
    }

    [Fact]
    public void The_interceptor_runs_inside_SaveChanges_before_any_database_access()
    {
        var movement = NewMovement();
        _context.Attach(movement);
        _context.Entry(movement).State = EntityState.Deleted;

        // The offline context would fail to connect; the interceptor refuses first.
        Should.Throw<InvalidOperationException>(() => _context.SaveChanges()).Message.ShouldContain("DATABASE.md §5");
    }

    private static StockMovement NewMovement()
    {
        var item = InventoryItem.Create(Guid.CreateVersion7(), Now);
        return item.Apply(StockMovementType.Adjustment, new Quantity(3m), new Money(1m), StockMovementSource.None, UserId, "count", false, Now).Value;
    }

    private static Expense NewExpense()
        => Expense.Create(Guid.CreateVersion7(), new Money(20m), new DateOnly(2026, 10, 1), PaymentSource.Other, null, null, UserId, Now).Value;
}
