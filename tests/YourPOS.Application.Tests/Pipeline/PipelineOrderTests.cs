using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Tests.Fakes;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class PipelineOrderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Command_RunsCorrelationValidationAuthorizationLicenseTransactionHandler_InOrder()
    {
        await using var harness = PipelineHarness.Create(s => s.AddSingleton<ICurrentUser, RecordingCurrentUser>());

        var result = await harness.Dispatcher.SendAsync(new OrderedCommand(), Ct);

        result.IsSuccess.ShouldBeTrue();
        harness.Steps.Steps.ShouldBe(["Correlation", "Validation", "Authorization", "LicensePolicy", "Transaction", "Handler"]);
        harness.UnitOfWork.Events.ShouldBe(["Begin", "Save", "Commit", "Dispose"]);
    }

    [Fact]
    public async Task Query_RunsCorrelationValidationAuthorizationHandler_WithoutLicenseGateOrTransaction()
    {
        await using var harness = PipelineHarness.Create(s => s.AddSingleton<ICurrentUser, RecordingCurrentUser>());

        var result = await harness.Dispatcher.QueryAsync(new OrderedQuery(), Ct);

        result.IsSuccess.ShouldBeTrue();
        harness.Steps.Steps.ShouldBe(["Correlation", "Validation", "Authorization", "Handler"]);
        harness.License.Reads.ShouldBe(0);
        harness.UnitOfWork.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task EachDispatch_GetsItsOwnScopeAndVersion7CorrelationId()
    {
        await using var harness = PipelineHarness.Create();
        var seen = harness.Services.GetRequiredService<CorrelationSightings>();

        await harness.Dispatcher.SendAsync(new CorrelationProbeCommand(), Ct);
        await harness.Dispatcher.SendAsync(new CorrelationProbeCommand(), Ct);

        seen.Ids.Count.ShouldBe(2);
        seen.Ids.Distinct().Count().ShouldBe(2);
        seen.Ids.ShouldAllBe(id => id.Version == 7);
        seen.Names.ShouldAllBe(name => name == nameof(CorrelationProbeCommand));
    }

    [Fact]
    public async Task LogScope_CarriesCorrelationIdAndTypeNameOnly()
    {
        await using var harness = PipelineHarness.Create();

        await harness.Dispatcher.SendAsync(new ValidatedCommand("secret-payload-value", 1), Ct);

        var records = harness.Logs.Records;
        records.ShouldNotBeEmpty();
        var scope = records[0].Scopes.OfType<IReadOnlyDictionary<string, object>>().Single();
        scope["Command"].ShouldBe(nameof(ValidatedCommand));
        scope["CorrelationId"].ShouldBeOfType<Guid>();
        records.ShouldAllBe(r => !r.Message.Contains("secret-payload-value", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HandlersFromAnotherAssembly_AreRegisteredByScanning()
    {
        await using var harness = PipelineHarness.Create();

        (await harness.Dispatcher.SendAsync(new AnonymousCommand(), Ct)).IsSuccess.ShouldBeTrue();
        (await harness.Dispatcher.QueryAsync(new AnonymousQuery(), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AddApplicationHandlersFrom_IsIdempotent()
    {
        var services = new ServiceCollection();
        services.AddApplicationHandlersFrom(typeof(PipelineOrderTests).Assembly);
        var count = services.Count;

        services.AddApplicationHandlersFrom(typeof(PipelineOrderTests).Assembly);

        services.Count.ShouldBe(count);
    }

    private sealed class RecordingCurrentUser(StepRecorder steps) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public bool IsSystem => false;

        public Guid? UserId { get; } = Guid.CreateVersion7();

        public Guid? SessionId { get; } = Guid.CreateVersion7();

        public string? Username => "recorder";

        public bool Has(string permission)
        {
            steps.Record("Authorization");
            return true;
        }
    }
}

[YourPOS.Application.Authorization.AllowAnonymous]
public sealed record CorrelationProbeCommand : ICommand<Unit>;

public sealed class CorrelationProbeCommandHandler(ICorrelationContext context, CorrelationSightings sightings) : ICommandHandler<CorrelationProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(CorrelationProbeCommand command, CancellationToken ct)
    {
        sightings.Ids.Add(context.CorrelationId);
        sightings.Names.Add(context.RequestName);
        return Task.FromResult(Result.Success(Unit.Value));
    }
}
