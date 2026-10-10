using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Startup;

namespace YourPOS.Application.Tests.Startup;

public sealed class CheckDatabaseHealthQueryHandlerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(DatabaseHealthStatus.Healthy)]
    [InlineData(DatabaseHealthStatus.MigrationsPending)]
    [InlineData(DatabaseHealthStatus.UnknownMigrationsApplied)]
    [InlineData(DatabaseHealthStatus.ConfigurationFailure)]
    [InlineData(DatabaseHealthStatus.Unavailable)]
    public async Task EveryStatus_IsReturnedAsSuccess_InsideTheReport(DatabaseHealthStatus status)
    {
        var report = new DatabaseHealthReport(status, [], [], []);
        var handler = new CheckDatabaseHealthQueryHandler(new FakeCheck(report));

        var result = await handler.HandleAsync(new CheckDatabaseHealthQuery(), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeSameAs(report);
    }

    [Fact]
    public void TheQuery_IsAnonymous_BecauseItRunsBeforeAnyUserExists()
        => typeof(CheckDatabaseHealthQuery).GetCustomAttributes(typeof(YourPOS.Application.Authorization.AllowAnonymousAttribute), inherit: false)
            .ShouldNotBeEmpty();

    private sealed class FakeCheck(DatabaseHealthReport report) : IDatabaseHealthCheck
    {
        public Task<DatabaseHealthReport> CheckAsync(CancellationToken ct) => Task.FromResult(report);
    }
}
