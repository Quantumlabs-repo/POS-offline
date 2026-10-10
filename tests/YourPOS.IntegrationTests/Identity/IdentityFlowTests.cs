using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Security;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Identity;

/// <summary>
/// Sign-in, first run, lockout, permission enforcement and user management through the REAL dispatcher pipeline over
/// real PostgreSQL as <c>yourpos_app</c> (PBKDF2 at a reduced iteration count for speed).
/// </summary>
public sealed class IdentityFlowTests(PostgresFixture postgres)
{
    private const string Password = "correct horse battery";
    private const string Temp = "temporary violet meadow";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SecretText Secret(string value) => new(value);

    private static InitialBusinessSetup Setup() => new(
        new StoreSettings("Corner Shop", "1 Main Street", "+961 1 000 000", "Asia/Beirut", "en"),
        new CurrencySettings("USD", "$", CurrencySymbolPosition.Prefix, 2, ".", ",", [1m, 5m, 10m]),
        "en");

    private static async Task<Guid> FirstRunAsync(IServiceProvider services, string username = "owner")
    {
        var result = await services.GetRequiredService<IDispatcher>().SendAsync(
            new CreateInitialOwnerCommand(Setup(), username, "The Owner", Secret(Password), null), Ct);
        result.IsSuccess.ShouldBeTrue();
        return result.Value.OwnerUserId;
    }

    private static async Task<Guid> StepUpAsync(IServiceProvider services, string username, string permission, string request)
    {
        var grant = await services.GetRequiredService<IDispatcher>().SendAsync(
            new RequestOverrideCommand(permission, request, username, Secret(Password)), Ct);
        grant.IsSuccess.ShouldBeTrue();
        return grant.Value.GrantId;
    }

    [Fact]
    public async Task FirstRun_CreatesOwnerStoreSettingsAndRecoveryCode_ThenRefusesASecondSetup()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        var dispatcher = services.GetRequiredService<IDispatcher>();

        var before = (await dispatcher.QueryAsync(new GetSignInContextQuery(), Ct)).Value;
        var created = await dispatcher.SendAsync(new CreateInitialOwnerCommand(Setup(), "owner", "The Owner", Secret(Password), "ar"), Ct);
        var after = (await dispatcher.QueryAsync(new GetSignInContextQuery(), Ct)).Value;
        var second = await dispatcher.SendAsync(new CreateInitialOwnerCommand(Setup(), "other", "Other", Secret(Password), null), Ct);

        before.IsFirstRunSetupRequired.ShouldBeTrue();
        created.IsSuccess.ShouldBeTrue();
        created.Value.RecoveryCode.Reveal().ShouldMatch("^[0-9A-HJKMNP-TV-Z]{5}(-[0-9A-HJKMNP-TV-Z]{5}){3}$");
        after.IsFirstRunSetupRequired.ShouldBeFalse();
        after.StoreName.ShouldBe("Corner Shop");
        second.Error!.Code.ShouldBe(IdentityErrorCodes.SetupAlreadyCompleted);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.users")).ShouldBe(1);
        (await app.ScalarAsync<string>("SELECT password_hash FROM pos.users")).ShouldStartWith("$pbkdf2-sha256$v=1$");
        (await app.ScalarAsync<string>("SELECT role_id::text FROM pos.users")).ShouldBe(SystemRoles.OwnerId.ToString());
        (await app.ScalarAsync<string>("SELECT code_hash FROM pos.owner_recovery")).ShouldStartWith("$pbkdf2-sha256$");
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'user.initial_owner_created'")).ShouldBe(1);
        (await app.ScalarAsync<string>("SELECT value->>'name' FROM pos.application_settings WHERE key = 'store'")).ShouldBe("Corner Shop");
    }

    [Fact]
    public async Task FirstRun_RunConcurrently_CreatesExactlyOneOwner()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        var dispatcher = services.GetRequiredService<IDispatcher>();

        var attempts = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => dispatcher.SendAsync(
            new CreateInitialOwnerCommand(Setup(), "owner" + i, "Owner " + i, Secret(Password), null), Ct)));

        attempts.Count(a => a.IsSuccess).ShouldBe(1);
        attempts.Where(a => a.IsFailure).ShouldAllBe(a => a.Error!.Code == IdentityErrorCodes.SetupAlreadyCompleted);
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.users")).ShouldBe(1);
    }

    [Fact]
    public async Task Login_BeginsTheSession_WithRolePermissions_AndAuditsWithTheUserAsActor()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        var ownerId = await FirstRunAsync(services);
        var dispatcher = services.GetRequiredService<IDispatcher>();

        var login = await dispatcher.SendAsync(new LoginCommand("OWNER", Secret(Password)), Ct);

        login.IsSuccess.ShouldBeTrue();
        login.Value.UserId.ShouldBe(ownerId);
        login.Value.Permissions.ShouldContain(PermissionCodes.UsersManage);
        var session = services.GetRequiredService<UserSessionContext>();
        session.IsAuthenticated.ShouldBeTrue();
        session.Has(PermissionCodes.RolesManage).ShouldBeTrue();
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT user_id::text FROM pos.audit_logs WHERE event_type = 'user.logged_in'")).ShouldBe(ownerId.ToString());
    }

    [Fact]
    public async Task WrongPasswords_CommitCountersAndAudit_ThenLockTheAccount_AndLockedLoginsAreNotCounted()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var clock = new FakeClock();
        await using var services = db.CreateApplicationServices(clock);
        await FirstRunAsync(services);
        var dispatcher = services.GetRequiredService<IDispatcher>();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var failed = await dispatcher.SendAsync(new LoginCommand("owner", Secret("wrong horse battery")), Ct);
            failed.Error!.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<int>("SELECT failed_login_count FROM pos.users")).ShouldBe(4);
        (await dispatcher.SendAsync(new LoginCommand("owner", Secret("wrong horse battery")), Ct)).Error!.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        (await app.ScalarAsync<int>("SELECT failed_login_count FROM pos.users")).ShouldBe(5);
        (await app.ScalarAsync<bool>("SELECT locked_until IS NOT NULL FROM pos.users")).ShouldBeTrue();

        var locked = await dispatcher.SendAsync(new LoginCommand("owner", Secret(Password)), Ct);
        locked.Error!.Code.ShouldBe(IdentityErrorCodes.AccountLocked);
        (await app.ScalarAsync<int>("SELECT failed_login_count FROM pos.users")).ShouldBe(5);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'user.locked_out'")).ShouldBe(1);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'user.login_failed'")).ShouldBeGreaterThanOrEqualTo(5);

        clock.Advance(TimeSpan.FromMinutes(2));
        (await dispatcher.SendAsync(new LoginCommand("owner", Secret(Password)), Ct)).IsSuccess.ShouldBeTrue();
        (await app.ScalarAsync<int>("SELECT failed_login_count FROM pos.users")).ShouldBe(0);
    }

    [Fact]
    public async Task UnknownUser_GetsTheGenericAnswer_AndLeavesNoUsernameInTheAudit()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        await FirstRunAsync(services);

        var result = await services.GetRequiredService<IDispatcher>().SendAsync(new LoginCommand("ghost-user", Secret(Password)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE metadata::text ILIKE '%ghost-user%'")).ShouldBe(0);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'user.login_failed'")).ShouldBe(1);
    }

    [Fact]
    public async Task LegacyCostHash_IsRehashedOnSuccessfulLogin_AndPersisted()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        await FirstRunAsync(services);
        var weak = await new Pbkdf2PasswordHasher(10).HashAsync(Password, Ct);
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("UPDATE pos.users SET password_hash = @hash", new { hash = weak });
        }

        var login = await services.GetRequiredService<IDispatcher>().SendAsync(new LoginCommand("owner", Secret(Password)), Ct);

        login.IsSuccess.ShouldBeTrue();
        await using var app = await db.OpenAppAsync();
        var stored = await app.ScalarAsync<string>("SELECT password_hash FROM pos.users");
        stored.ShouldNotBe(weak);
        stored.ShouldContain("$i=1000$");
    }

    [Fact]
    public async Task Cashier_CannotManageUsers_EvenWhenDispatchedDirectly_AndTheDenialIsPersisted()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        await FirstRunAsync(services);
        var dispatcher = services.GetRequiredService<IDispatcher>();
        (await dispatcher.SendAsync(new LoginCommand("owner", Secret(Password)), Ct)).IsSuccess.ShouldBeTrue();
        var created = await dispatcher.SendAsync(new CreateUserCommand(
            "kim", "Kim", SystemRoles.CashierId, Secret(Temp), null, await StepUpAsync(services, "owner", PermissionCodes.UsersManage, nameof(CreateUserCommand))), Ct);
        created.IsSuccess.ShouldBeTrue();
        await dispatcher.SendAsync(new LogoutCommand(), Ct);
        (await dispatcher.SendAsync(new LoginCommand("kim", Secret(Temp)), Ct)).Value.MustChangePassword.ShouldBeTrue();
        (await dispatcher.SendAsync(new ChangeOwnPasswordCommand(Secret(Temp), Secret("violet mango sunrise")), Ct)).IsSuccess.ShouldBeTrue();

        var list = await dispatcher.QueryAsync(new ListUsersQuery(), Ct);
        var disable = await dispatcher.SendAsync(new DisableUserCommand(created.Value), Ct);
        var reset = await dispatcher.SendAsync(new ResetUserPasswordCommand(created.Value, Secret(Temp)), Ct);

        list.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        disable.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        reset.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'permission.denied'")).ShouldBeGreaterThanOrEqualTo(1);
        (await app.ScalarAsync<bool>("SELECT is_active FROM pos.users WHERE username = 'kim'")).ShouldBeTrue();
    }

    [Fact]
    public async Task OwnerManagesUsers_DisabledUserCannotSignIn_AndEveryChangeIsAudited()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        await FirstRunAsync(services);
        var dispatcher = services.GetRequiredService<IDispatcher>();
        await dispatcher.SendAsync(new LoginCommand("owner", Secret(Password)), Ct);

        var kim = (await dispatcher.SendAsync(new CreateUserCommand(
            "kim", "Kim", SystemRoles.CashierId, Secret(Temp), "ar", await StepUpAsync(services, "owner", PermissionCodes.UsersManage, nameof(CreateUserCommand))), Ct)).Value;
        var updated = await dispatcher.SendAsync(new UpdateUserCommand(
            kim, "Kim K.", SystemRoles.ManagerId, "ar", await StepUpAsync(services, "owner", PermissionCodes.UsersManage, nameof(UpdateUserCommand))), Ct);
        var disabled = await dispatcher.SendAsync(new DisableUserCommand(
            kim, await StepUpAsync(services, "owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);
        var listed = (await dispatcher.QueryAsync(new ListUsersQuery(), Ct)).Value;
        await dispatcher.SendAsync(new LogoutCommand(), Ct);
        var login = await dispatcher.SendAsync(new LoginCommand("kim", Secret(Temp)), Ct);

        updated.IsSuccess.ShouldBeTrue();
        disabled.IsSuccess.ShouldBeTrue();
        listed.Select(u => u.Username).ShouldBe(["kim", "owner"]);
        listed.Single(u => u.Username == "kim").IsActive.ShouldBeFalse();
        login.Error!.Code.ShouldBe(IdentityErrorCodes.AccountDisabled);
        services.GetRequiredService<UserSessionContext>().IsAuthenticated.ShouldBeFalse();
        await using var app = await db.OpenAppAsync();
        var events = await app.ListAsync<string>("SELECT event_type FROM pos.audit_logs ORDER BY occurred_at, id");
        events.ShouldContain("user.created");
        events.ShouldContain("user.updated");
        events.ShouldContain("user.role_changed");
        events.ShouldContain("user.disabled");
        events.ShouldContain("override.granted");
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE metadata::text LIKE '%' || @secret || '%'", new { secret = Temp })).ShouldBe(0);
    }

    [Fact]
    public async Task RecoveryCode_ResetsTheOwnerPassword_Once_AndWrongCodesAreCounted()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        var dispatcher = services.GetRequiredService<IDispatcher>();
        var code = (await dispatcher.SendAsync(new CreateInitialOwnerCommand(Setup(), "owner", "The Owner", Secret(Password), null), Ct)).Value.RecoveryCode;

        var wrong = await dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", Secret("AAAAA-AAAAA-AAAAA-AAAAA"), Secret("brand new violet pw")), Ct);
        await using var app = await db.OpenAppAsync();
        var counted = await app.ScalarAsync<int>("SELECT failed_attempt_count FROM pos.owner_recovery");
        var recovered = await dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", code, Secret("brand new violet pw")), Ct);
        var reused = await dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", code, Secret("another new violet pw")), Ct);

        wrong.Error!.Code.ShouldBe(IdentityErrorCodes.RecoveryCodeInvalid);
        counted.ShouldBe(1);
        recovered.IsSuccess.ShouldBeTrue();
        recovered.Value.NewRecoveryCode.Reveal().ShouldNotBe(code.Reveal());
        reused.IsFailure.ShouldBeTrue();
        (await dispatcher.SendAsync(new LoginCommand("owner", Secret("brand new violet pw")), Ct)).IsSuccess.ShouldBeTrue();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'recovery_code.used'")).ShouldBe(1);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'recovery_code.use_failed'")).ShouldBe(2); // wrong code, then the consumed one
    }

    [Fact]
    public async Task TheOnlyActiveOwner_CannotBeDeactivated_ByTheDatabaseEither()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = db.CreateApplicationServices();
        await FirstRunAsync(services);

        await using var app = await db.OpenAppAsync();
        var failure = await Should.ThrowAsync<Npgsql.PostgresException>(() => app.ExecAsync("UPDATE pos.users SET is_active = false"));

        failure.SqlState.ShouldNotBeNull();
        (await app.ScalarAsync<bool>("SELECT is_active FROM pos.users")).ShouldBeTrue();
    }
}
