using Npgsql;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests;

public sealed class PostgresConnectivityTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Can_connect_and_run_select_1()
    {
        postgres.SkipIfUnavailable();
        var ct = TestContext.Current.CancellationToken;

        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT 1", connection);

        (await command.ExecuteScalarAsync(ct)).ShouldBe(1);
        connection.PostgreSqlVersion.Major.ShouldBe(17);
    }
}
