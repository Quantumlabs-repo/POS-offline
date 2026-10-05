using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;
using YourPOS.Infrastructure.Persistence.Audit;

namespace YourPOS.Infrastructure.Tests.Persistence;

public sealed class AuditPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Record_takes_actor_session_time_and_correlation_from_the_ambient_services()
    {
        var user = new TestUser(Guid.CreateVersion7(), Guid.CreateVersion7());
        var correlation = Guid.CreateVersion7();
        var entityId = Guid.CreateVersion7();

        var record = Factory(user, correlation).Create(new AuditEntry("sale.completed", "Sale", entityId.ToString(), new Dictionary<string, object?>
        {
            ["total"] = new Money(12.5m),
            ["quantity"] = new Quantity(2m),
            ["type"] = StockMovementType.InitialStock,
        }));

        record.Id.Version.ShouldBe(7);
        record.OccurredAt.ShouldBe(Now);
        record.UserId.ShouldBe(user.UserId);
        record.SessionId.ShouldBe(user.SessionId);
        record.CorrelationId.ShouldBe(correlation);
        record.EntityId.ShouldBe(entityId);
        record.Outcome.ShouldBe(AuditOutcome.Success);

        using var metadata = JsonDocument.Parse(record.Metadata!);
        metadata.RootElement.GetProperty("total").GetDecimal().ShouldBe(12.5m);
        metadata.RootElement.GetProperty("quantity").GetDecimal().ShouldBe(2m);
        metadata.RootElement.GetProperty("type").GetString().ShouldBe("INITIAL_STOCK");
    }

    [Fact]
    public void System_events_have_no_user_and_carry_the_system_actor()
    {
        var record = Factory(TestUser.System, Guid.Empty).Create(new AuditEntry("backup.created", null, null, new Dictionary<string, object?>()));

        record.UserId.ShouldBeNull();
        record.SessionId.ShouldBeNull();
        record.CorrelationId.ShouldBeNull();
        record.Metadata.ShouldBe("""{"actor":"system"}""");
    }

    [Theory]
    [InlineData("permission.denied", AuditOutcome.Denied)]
    [InlineData("override.denied", AuditOutcome.Denied)]
    [InlineData("user.login_failed", AuditOutcome.Failure)]
    [InlineData("backup.failed", AuditOutcome.Failure)]
    [InlineData("recovery_code.use_failed", AuditOutcome.Failure)]
    [InlineData("sale.completed", AuditOutcome.Success)]
    public void Outcome_defaults_from_the_event_type(string eventType, AuditOutcome expected)
        => AuditRecordFactory.DefaultOutcome(eventType).ShouldBe(expected);

    [Fact]
    public void Explicit_outcome_and_approver_win()
    {
        var approver = Guid.CreateVersion7();
        var record = Factory(new TestUser(Guid.CreateVersion7(), null), Guid.Empty).Create(
            new AuditEntry("sale.refunded", null, null, new Dictionary<string, object?>()) { Outcome = AuditOutcome.Failure, ApproverUserId = approver });

        record.Outcome.ShouldBe(AuditOutcome.Failure);
        record.ApproverUserId.ShouldBe(approver);
        record.Metadata.ShouldBeNull();
    }

    [Theory]
    [InlineData("Sale.Completed")]
    [InlineData("sale")]
    [InlineData("sale.completed.twice")]
    [InlineData("sale-completed")]
    public void Malformed_event_types_and_entity_ids_are_programming_errors(string eventType)
    {
        var factory = Factory(new TestUser(Guid.CreateVersion7(), null), Guid.Empty);

        Should.Throw<ArgumentException>(() => factory.Create(new AuditEntry(eventType, null, null, new Dictionary<string, object?>())));
        Should.Throw<ArgumentException>(() => factory.Create(new AuditEntry("sale.completed", "Sale", "not-a-guid", new Dictionary<string, object?>())));
    }

    [Fact]
    public void Sensitive_looking_metadata_keys_are_masked()
    {
        var json = AuditMetadataSerializer.Serialize(new Dictionary<string, object?>
        {
            ["newPassword"] = "hunter2",
            ["codeHash"] = "v1$abc",
            ["connectionString"] = "Host=x;Password=y",
            ["reason"] = "ok",
        })!;

        json.ShouldNotContain("hunter2");
        json.ShouldNotContain("v1$abc");
        json.ShouldNotContain("Password=y");
        json.ShouldContain("\"reason\":\"ok\"");
    }

    [Fact]
    public void Sensitive_keys_are_masked_at_every_depth()
    {
        var json = AuditMetadataSerializer.Serialize(new Dictionary<string, object?>
        {
            ["user"] = new Dictionary<string, object?>
            {
                ["username"] = "maya",
                ["password"] = "nested-hunter2",
                ["profile"] = new { PinHash = "v1$pin", Display = "Maya" },
            },
            ["approvals"] = new object[]
            {
                new Dictionary<string, object?> { ["approverPassword"] = "in-array-secret", ["step"] = 1 },
                new[] { new { ApiToken = "deep-token", Note = "kept" } },
            },
            ["reason"] = "ok",
        })!;

        foreach (var secret in new[] { "nested-hunter2", "v1$pin", "in-array-secret", "deep-token" })
        {
            json.ShouldNotContain(secret);
        }

        using var document = System.Text.Json.JsonDocument.Parse(json);
        var root = document.RootElement;
        root.GetProperty("user").GetProperty("username").GetString().ShouldBe("maya");
        root.GetProperty("user").GetProperty("password").GetString().ShouldBe("***");
        root.GetProperty("user").GetProperty("profile").GetProperty("PinHash").GetString().ShouldBe("***");
        root.GetProperty("user").GetProperty("profile").GetProperty("Display").GetString().ShouldBe("Maya");
        root.GetProperty("approvals")[0].GetProperty("approverPassword").GetString().ShouldBe("***");
        root.GetProperty("approvals")[0].GetProperty("step").GetInt32().ShouldBe(1);
        root.GetProperty("approvals")[1][0].GetProperty("ApiToken").GetString().ShouldBe("***");
        root.GetProperty("approvals")[1][0].GetProperty("Note").GetString().ShouldBe("kept");
        root.GetProperty("reason").GetString().ShouldBe("ok");
    }

    [Fact]
    public void Masking_keeps_the_value_conventions_and_key_order()
    {
        AuditMetadataSerializer.Serialize(new Dictionary<string, object?>
        {
            ["b"] = new Dictionary<string, object?> { ["amount"] = 1.50m },
            ["a"] = "x",
        }).ShouldBe("""{"a":"x","b":{"amount":1.50}}""");
    }

    [Fact]
    public void Audit_trail_stages_the_row_in_the_scoped_context_without_saving()
    {
        using var context = OfflineContext.Create();
        var trail = new AuditTrail(context, Factory(new TestUser(Guid.CreateVersion7(), null), Guid.Empty));

        trail.Stage(new AuditEntry("product.price_changed", "Product", Guid.CreateVersion7().ToString(), new Dictionary<string, object?>()));

        context.ChangeTracker.Entries<Infrastructure.Persistence.Records.AuditLogRecord>().Single().State.ShouldBe(EntityState.Added);
    }

    private static AuditRecordFactory Factory(ICurrentUser user, Guid correlationId)
    {
        var services = new ServiceCollection()
            .AddSingleton(user)
            .AddSingleton<ICorrelationContext>(new TestCorrelation(correlationId))
            .BuildServiceProvider();
        return new AuditRecordFactory(new FixedClock(Now), services);
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    private sealed class TestCorrelation(Guid id) : ICorrelationContext
    {
        public Guid CorrelationId { get; } = id;

        public string? RequestName => "TestCommand";
    }

    private sealed class TestUser(Guid? userId, Guid? sessionId, bool isSystem = false) : ICurrentUser
    {
        public static TestUser System => new(null, null, isSystem: true);

        public bool IsAuthenticated => UserId is not null;

        public bool IsSystem { get; } = isSystem;

        public Guid? UserId { get; } = userId;

        public Guid? SessionId { get; } = sessionId;

        public string? Username => null;

        public bool Has(string permission) => false;
    }
}
