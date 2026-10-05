using Npgsql;
using YourPOS.Application.Common;
using YourPOS.Domain.Common;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Errors;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Constraints;

/// <summary>
/// The three routines.sql triggers (DATABASE.md §5, D10) exercised as yourpos_app, and their translation to the
/// intended Error category/code (NpgsqlExceptionTranslator, PersistenceConflictCodes).
/// </summary>
public sealed class TriggerTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task YP001_a_closed_session_is_frozen()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await CloseSessionAsync(services, store.Session.Id, store.Owner.Id);

        await using var app = await db.OpenAppAsync();
        var update = await app.ShouldFailAsync("UPDATE pos.cash_sessions SET closing_note = 'edited' WHERE id = @id", "YP001", args: new { id = store.Session.Id });
        update.MessageText.ShouldStartWith("cash_session_closed:");
        Sql.Translate(update).ShouldBe(Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.CashSessionClosed));

        // Even a no-op update and the owner role are refused; DELETE is refused by the trigger for the owner too.
        await app.ShouldFailAsync("UPDATE pos.cash_sessions SET status = status WHERE id = @id", "YP001", args: new { id = store.Session.Id });
        await using var owner = await db.OpenOwnerAsync();
        await owner.ShouldFailAsync("DELETE FROM pos.cash_sessions WHERE id = @id", "YP001", args: new { id = store.Session.Id });
    }

    [Fact]
    public async Task YP002_opening_fields_are_immutable_and_open_sessions_are_never_deleted()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var other = await services.AddUserAsync("manager", SystemRoles.ManagerId);
        await using var app = await db.OpenAppAsync();
        var id = store.Session.Id;

        foreach (var sql in new[]
        {
            "UPDATE pos.cash_sessions SET opening_amount = opening_amount + 1 WHERE id = @id",
            "UPDATE pos.cash_sessions SET opened_at = opened_at - interval '1 hour' WHERE id = @id",
            "UPDATE pos.cash_sessions SET opened_by_user_id = @other WHERE id = @id",
            "UPDATE pos.cash_sessions SET id = gen_random_uuid() WHERE id = @id",
            "UPDATE pos.cash_sessions SET status = 'PAUSED' WHERE id = @id",
        })
        {
            var exception = await app.ShouldFailAsync(sql, "YP002", args: new { id, other = other.Id });
            exception.MessageText.ShouldStartWith("cash_session_invalid_change:");
            Sql.Translate(exception).ShouldBe(Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.CashSessionInvalidChange));
        }

        // The app role has no DELETE at all; the owner hits the trigger.
        await app.ShouldBeDeniedAsync("DELETE FROM pos.cash_sessions WHERE id = @id", new { id });
        await using var owner = await db.OpenOwnerAsync();
        await owner.ShouldFailAsync("DELETE FROM pos.cash_sessions WHERE id = @id", "YP002", args: new { id });

        // Allowed while open: the closing note (and the close itself, see YP001 test).
        (await app.ExecAsync("UPDATE pos.cash_sessions SET closing_note = 'counting' WHERE id = @id", new { id })).ShouldBe(1);
    }

    [Fact]
    public async Task YP003_an_expense_is_voided_once_and_YP004_nothing_else_ever_changes()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        var category = await services.AddExpenseCategoryAsync();
        var expense = Expense.Create(category.Id, new Money(12m), DateOnly.FromDateTime(services.Now().UtcDateTime), PaymentSource.Other, null, "Fuel", owner.Id, services.Now()).Value;
        await using (var scope = services.Scope())
        {
            scope.Context.Expenses.Add(expense);
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        // The sanctioned void through EF (column-level UPDATE of the three void columns).
        await using (var scope = services.Scope())
        {
            var tracked = await scope.Context.Expenses.FindAsync([expense.Id], Ct);
            tracked!.Void("Entered twice", owner.Id, services.Now()).IsSuccess.ShouldBeTrue();
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT void_reason FROM pos.expenses WHERE id = @id", new { id = expense.Id })).ShouldBe("Entered twice");

        var again = await app.ShouldFailAsync("UPDATE pos.expenses SET void_reason = 'changed my mind' WHERE id = @id", "YP003", args: new { id = expense.Id });
        again.MessageText.ShouldStartWith("expense_already_voided:");
        Sql.Translate(again).ShouldBe(Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.ExpenseAlreadyVoided));
        await app.ShouldFailAsync("UPDATE pos.expenses SET voided_at = NULL, voided_by_user_id = NULL, void_reason = NULL WHERE id = @id", "YP003", args: new { id = expense.Id });

        // YP004 is unreachable for the app role (column grants stop it first); the owner role hits the trigger.
        var unvoided = Expense.Create(category.Id, new Money(3m), DateOnly.FromDateTime(services.Now().UtcDateTime), PaymentSource.Other, null, null, owner.Id, services.Now()).Value;
        await using (var scope = services.Scope())
        {
            scope.Context.Expenses.Add(unvoided);
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await app.ShouldBeDeniedAsync("UPDATE pos.expenses SET amount = 4 WHERE id = @id", new { id = unvoided.Id });
        await using var ownerConnection = await db.OpenOwnerAsync();
        var invalid = await ownerConnection.ShouldFailAsync(
            "UPDATE pos.expenses SET amount = 4, voided_at = now(), voided_by_user_id = created_by_user_id, void_reason = 'x' WHERE id = @id",
            "YP004", args: new { id = unvoided.Id });
        invalid.MessageText.ShouldStartWith("expense_invalid_change:");
        Sql.Translate(invalid).ShouldBe(Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.ExpenseInvalidChange));
    }

    [Fact]
    public async Task YP005_at_least_one_active_owner_is_checked_at_commit()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var first = await services.AddOwnerAsync("owner1");

        // Deactivating the only Owner fails at COMMIT (the implicit SaveChanges transaction).
        var lastOwner = await Should.ThrowAsync<Exception>(async () =>
        {
            await using var scope = services.Scope();
            var user = await scope.Context.Users.FindAsync([first.Id], Ct);
            user!.Deactivate(services.Now());
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        });
        var postgresError = FindPostgres(lastOwner);
        postgresError.SqlState.ShouldBe("YP005");
        postgresError.MessageText.ShouldStartWith("owner_invariant:");
        Sql.Translate(lastOwner).ShouldBe(Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.OwnerInvariant));

        // Demoting the only Owner with raw SQL as the app role fails the same way (autocommit).
        await using var app = await db.OpenAppAsync();
        await app.ShouldFailAsync("UPDATE pos.users SET role_id = @cashier WHERE id = @id", "YP005", args: new { cashier = SystemRoles.CashierId, id = first.Id });

        // Deferred: demoting one Owner while promoting another inside one transaction is allowed.
        var second = await services.AddUserAsync("manager1", SystemRoles.ManagerId);
        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            var demoted = await scope.Context.Users.FindAsync([first.Id], Ct);
            demoted!.ChangeRole(SystemRoles.ManagerId, services.Now());
            await scope.UnitOfWork.SaveChangesAsync(Ct);
            var promoted = await scope.Context.Users.FindAsync([second.Id], Ct);
            promoted!.ChangeRole(SystemRoles.OwnerId, services.Now());
            await scope.UnitOfWork.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
        }

        (await app.ScalarAsync<Guid>("SELECT id FROM pos.users WHERE role_id = @owner AND is_active", new { owner = SystemRoles.OwnerId })).ShouldBe(second.Id);
        (await app.ScalarAsync<bool>("SELECT is_active FROM pos.users WHERE id = @id", new { id = first.Id })).ShouldBeTrue();
    }

    [Fact]
    public async Task YP005_two_concurrent_owner_demotions_cannot_both_commit()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var a = await services.AddOwnerAsync("ownera");
        var b = await services.AddOwnerAsync("ownerb");

        await using var first = await db.OpenAppAsync();
        await using var second = await db.OpenAppAsync();
        await using var t1 = await first.BeginTransactionAsync(Ct);
        await using var t2 = await second.BeginTransactionAsync(Ct);
        await first.ExecAsync("UPDATE pos.users SET is_active = false WHERE id = @id", new { id = a.Id });
        await second.ExecAsync("UPDATE pos.users SET is_active = false WHERE id = @id", new { id = b.Id });

        await t1.CommitAsync(Ct);
        var exception = await Should.ThrowAsync<PostgresException>(() => t2.CommitAsync(Ct));
        exception.SqlState.ShouldBe("YP005");

        await using var check = await db.OpenAppAsync();
        (await check.ScalarAsync<long>("SELECT count(*) FROM pos.users WHERE is_active AND role_id = @owner", new { owner = SystemRoles.OwnerId })).ShouldBe(1);
    }

    private static async Task CloseSessionAsync(IServiceProvider services, Guid sessionId, Guid userId)
    {
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var session = await scope.CashSessions.GetOpenForUpdateAsync(Ct);
        session!.Id.ShouldBe(sessionId);
        var expected = await scope.CashSessions.ComputeExpectedCashAsync(sessionId, Ct);
        session.Close(expected, expected, null, userId, services.Now().AddMinutes(5)).IsSuccess.ShouldBeTrue();
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
    }

    private static PostgresException FindPostgres(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres;
            }
        }

        throw new ShouldAssertException($"No PostgresException in {exception}");
    }
}
