using System.Text.Json;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Tests.Identity.Authentication;

/// <summary>Shared helpers for the authentication handler tests (real dispatcher over the PipelineHarness fakes).</summary>
internal static class AuthenticationTestKit
{
    public const string Password = "correct horse battery";
    public const string WrongPassword = "wrong horse battery";

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static SecretText Secret(string value) => new(value);

    public static Task<Result<LoginResult>> LoginAsync(this PipelineHarness harness, string username, string password = Password)
        => harness.Dispatcher.SendAsync(new LoginCommand(username, Secret(password)), Ct);

    /// <summary>Seeds a user and signs them in through LoginCommand; returns the user.</summary>
    public static async Task<User> SignInAsAsync(this PipelineHarness harness, string username, Guid roleId)
    {
        var user = harness.Identity.Seed(username, roleId);
        (await harness.LoginAsync(username)).IsSuccess.ShouldBeTrue();
        return user;
    }

    /// <summary>
    /// What the real ISecurityCounterWriter does to the row: applies the last committed counter write to the user (the
    /// fake writer only records). The handler computed absolute values from the loaded row, so one increment matches.
    /// </summary>
    public static void ApplyLastCounterWrite(this PipelineHarness harness, User user)
    {
        var values = harness.Counters.Committed[^1].Values.ShouldNotBeNull();
        user.RecordFailedLogin(values.LockedUntil, values.LastFailedAt);
        user.FailedLoginCount.ShouldBe(values.FailedCount);
    }

    /// <summary>Applies the last committed recovery counter write to the fake recovery row.</summary>
    public static void ApplyLastRecoveryWrite(this PipelineHarness harness)
    {
        var values = harness.Counters.Committed[^1].Values.ShouldNotBeNull();
        harness.Identity.Recovery = harness.Identity.Recovery! with { FailedAttemptCount = values.FailedCount, LockedUntil = values.LockedUntil };
    }

    /// <summary>Every audit entry the handlers produced: staged (committed with Save) and counter-writer rows.</summary>
    public static IReadOnlyList<AuditEntry> AllAudit(this PipelineHarness harness)
        => [.. harness.AuditTrail.Staged, .. harness.Counters.Committed.SelectMany(w => w.AdditionalAudit.Prepend(w.FailureAudit))];

    /// <summary>Serializes every audit metadata value (and the counter values) so a secret can be searched for.</summary>
    public static string SerializedAudit(this PipelineHarness harness)
        => JsonSerializer.Serialize(harness.AllAudit().Select(entry => new { entry.EventType, entry.EntityId, entry.Metadata }));

    public static InitialBusinessSetup Setup(string storeName = "Corner Shop") => new(
        new StoreSettings(storeName, "1 Main Street", "+1 555 0100", "UTC", "en"),
        new CurrencySettings("USD", "$", CurrencySymbolPosition.Prefix, 2, ".", ",", [1m, 5m, 10m]),
        "en");

    public static CreateInitialOwnerCommand InitialOwner(string username = "owner", string password = Password, InitialBusinessSetup? setup = null)
        => new(setup ?? Setup(), username, "The Owner", Secret(password), null);

    public static IReadOnlySet<string> Defaults(SystemRole role) => PermissionCatalog.DefaultPermissionsFor(role);

    public static int SaveCount(this FakeUnitOfWork unitOfWork) => unitOfWork.Events.Count(e => e == "Save");
}

/// <summary>An override-eligible, grant-bearing probe command (sales.receipt.reprint).</summary>
[RequiresPermission(PermissionCodes.SalesReceiptReprint)]
public sealed record ReprintProbeCommand(Guid? GrantId = null) : ICommand<Unit>, IGrantBearer;

public sealed class ReprintProbeCommandHandler : ICommandHandler<ReprintProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(ReprintProbeCommand command, CancellationToken ct) => Task.FromResult(Result.Success(Unit.Value));
}

/// <summary>A second grant-bearing probe with the same permission: a grant for one must not admit the other.</summary>
[RequiresPermission(PermissionCodes.SalesReceiptReprint)]
public sealed record OtherReprintProbeCommand(Guid? GrantId = null) : ICommand<Unit>, IGrantBearer;

public sealed class OtherReprintProbeCommandHandler : ICommandHandler<OtherReprintProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(OtherReprintProbeCommand command, CancellationToken ct) => Task.FromResult(Result.Success(Unit.Value));
}
