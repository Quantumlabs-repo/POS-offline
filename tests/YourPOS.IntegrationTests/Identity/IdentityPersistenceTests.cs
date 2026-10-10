using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Identity;

/// <summary>Port-level behaviour of the Phase 4 persistence adapters as <c>yourpos_app</c> against real PostgreSQL.</summary>
public sealed class IdentityPersistenceTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UsernameLookup_IsCaseInsensitive_AndOwnersAreCountedByActiveRole()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateServices();
        var owner = await services.AddOwnerAsync("Owner");
        await services.AddUserAsync("kim", SystemRoles.CashierId);
        var inactive = await services.AddUserAsync("second", SystemRoles.OwnerId);
        await using (var scope = services.Scope())
        {
            var tracked = await scope.Get<IUserRepository>().GetAsync(inactive.Id, Ct);
            tracked!.Deactivate(services.Now());
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using var read = services.Scope();
        var users = read.Get<IUserRepository>();

        (await users.FindByUsernameAsync(Username.Parse("OWNER"), Ct))!.Id.ShouldBe(owner.Id);
        (await users.UsernameExistsAsync(Username.Parse("KIM"), null, Ct)).ShouldBeTrue();
        (await users.UsernameExistsAsync(Username.Parse("kim"), (await users.FindByUsernameAsync(Username.Parse("kim"), Ct))!.Id, Ct)).ShouldBeFalse();
        (await users.CountActiveOwnersAsync(null, Ct)).ShouldBe(1);
        (await users.CountActiveOwnersAsync(owner.Id, Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task TheCounterWriter_CommitsCountersAndAudit_EvenWhenTheCallersTransactionRollsBack()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateServices();
        await services.AddOwnerAsync();
        var user = await services.AddUserAsync("kim", SystemRoles.CashierId);
        var lockedUntil = services.Now().AddMinutes(1);

        await using (var scope = services.Scope())
        {
            await using var outer = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            await scope.Get<ISecurityCounterWriter>().WriteAsync(
                new SecurityCounterWrite(SecurityCounterKinds.FailedLogin, user.Id, new AuditEntry("user.login_failed", "User", user.Id.ToString(), new Dictionary<string, object?>()))
                {
                    Values = new SecurityCounterValues(5, lockedUntil, services.Now()),
                    AdditionalAudit = [new AuditEntry("user.locked_out", "User", user.Id.ToString(), new Dictionary<string, object?>())],
                },
                Ct);
            await outer.RollbackAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<int>("SELECT failed_login_count FROM pos.users WHERE username = 'kim'")).ShouldBe(5);
        (await app.ScalarAsync<bool>("SELECT locked_until IS NOT NULL FROM pos.users WHERE username = 'kim'")).ShouldBeTrue();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type IN ('user.login_failed','user.locked_out')")).ShouldBe(2);
    }

    [Fact]
    public async Task TheCounterWriter_RejectsUnknownKinds_AndMissingRows_WithoutWritingAnything()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateServices();
        await using var scope = services.Scope();
        var writer = scope.Get<ISecurityCounterWriter>();
        var audit = new AuditEntry("user.login_failed", "User", null, new Dictionary<string, object?>());

        await Should.ThrowAsync<ArgumentException>(() => writer.WriteAsync(new SecurityCounterWrite("bogus", null, audit), Ct));
        await Should.ThrowAsync<InvalidOperationException>(() => writer.WriteAsync(
            new SecurityCounterWrite(SecurityCounterKinds.FailedLogin, Guid.NewGuid(), audit) { Values = new SecurityCounterValues(1, null, services.Now()) }, Ct));

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs")).ShouldBe(0);
    }

    [Fact]
    public async Task TheSetupLock_BlocksASecondTransaction_UntilTheFirstEnds()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateServices();
        await using var first = services.Scope();
        await using var second = services.Scope();
        await using var firstTransaction = await first.UnitOfWork.BeginTransactionAsync(Ct);
        await first.Get<IFirstRunSetupLock>().AcquireAsync(Ct);

        await using var secondTransaction = await second.UnitOfWork.BeginTransactionAsync(Ct);
        var blocked = second.Get<IFirstRunSetupLock>().AcquireAsync(Ct);
        await db.WaitForLockWaitersAsync(1, blocked);
        blocked.IsCompleted.ShouldBeFalse();

        await firstTransaction.RollbackAsync(Ct);
        await blocked.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        await secondTransaction.RollbackAsync(Ct);
    }

    [Fact]
    public async Task TheSetupLock_RequiresATransaction()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateServices();
        await using var scope = services.Scope();

        await Should.ThrowAsync<InvalidOperationException>(() => scope.Get<IFirstRunSetupLock>().AcquireAsync(Ct));
    }

    [Fact]
    public async Task BusinessSettings_FallBackToSeededDefaults_OnMalformedValues_AndNeverThrow()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""UPDATE pos.application_settings SET value = '{"name":7,"defaultUiLanguage":"zz"}'::jsonb WHERE key = 'store'""");
            await owner.ExecAsync("""UPDATE pos.application_settings SET value = '{"idleLockMinutes":"soon"}'::jsonb WHERE key = 'security'""");
        }

        await using var services = db.CreateServices();
        await using var scope = services.Scope();
        var store = scope.Get<IBusinessSettingsStore>();

        var storeSettings = await store.GetStoreAsync(Ct);
        var security = await store.GetSecurityAsync(Ct);

        storeSettings.Name.ShouldBeEmpty();
        storeSettings.DefaultUiLanguage.ShouldBe("en");
        security.IdleLockMinutes.ShouldBeInRange(1, 60);
    }

    [Fact]
    public async Task InitialSetup_ReplacesStoreAndCurrency_KeepsStoredDenominations_AndSetsOnlyTheReceiptLanguage()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        await using (var app = await db.OpenAppAsync())
        {
            await app.ExecAsync("UPDATE pos.application_settings SET value = jsonb_set(value, '{footer}', '\"Thank you\"') WHERE key = 'receipt'");
        }

        await using (var scope = services.Scope())
        {
            await scope.Get<IBusinessSettingsStore>().StageInitialSetupAsync(
                new InitialBusinessSetup(
                    new StoreSettings("Shop", "Street 1", "123", "UTC", "ar"),
                    new CurrencySettings("LBP", "L", CurrencySymbolPosition.Suffix, 0, ".", ",", null),
                    "ar"),
                owner.Id, services.Now(), Ct);
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using var read = await db.OpenAppAsync();
        (await read.ScalarAsync<string>("SELECT value->>'name' FROM pos.application_settings WHERE key = 'store'")).ShouldBe("Shop");
        (await read.ScalarAsync<string>("SELECT value->>'symbolPosition' FROM pos.application_settings WHERE key = 'currency'")).ShouldBe("suffix");
        (await read.ScalarAsync<bool>("SELECT value ? 'cashDenominations' FROM pos.application_settings WHERE key = 'currency'")).ShouldBeTrue();
        (await read.ScalarAsync<string>("SELECT value->>'language' FROM pos.application_settings WHERE key = 'receipt'")).ShouldBe("ar");
        (await read.ScalarAsync<string>("SELECT value->>'footer' FROM pos.application_settings WHERE key = 'receipt'")).ShouldBe("Thank you");
    }

    [Fact]
    public async Task IdentityQueries_ExposeNoHashes_AndOrderUsersByUsername()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateServices();
        await services.AddOwnerAsync("boss");
        await services.AddUserAsync("zed", SystemRoles.CashierId);
        await services.AddUserAsync("Amal", SystemRoles.ManagerId);

        await using var scope = services.Scope();
        var queries = scope.Get<IIdentityQueries>();
        var users = await queries.ListUsersAsync(true, Ct);
        var roles = await queries.ListRolesAsync(Ct);

        users.Select(u => u.Username).ShouldBe(["Amal", "boss", "zed"]);
        typeof(UserSummary).GetProperties().ShouldNotContain(p => p.Name.Contains("Hash", StringComparison.OrdinalIgnoreCase));
        roles.Select(r => r.Name).ShouldBe(["Owner", "Manager", "Cashier"]);
        roles.Single(r => r.Name == "Owner").Permissions.Count.ShouldBeGreaterThan(30);
    }
}
