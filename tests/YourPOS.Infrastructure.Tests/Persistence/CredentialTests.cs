using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Credentials;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Persistence;

public sealed class CredentialTests : IDisposable
{
    private readonly TempDirectory _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public void Credential_file_round_trips_through_the_protector_with_its_header()
    {
        var createdAt = new DateTimeOffset(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);

        var bytes = CredentialFileFormat.Encode("p@ss-word", createdAt, new XorProtector());

        bytes[..4].ShouldBe("YPCR"u8.ToArray());
        bytes[4].ShouldBe(CredentialFileFormat.CurrentVersion);
        System.Text.Encoding.UTF8.GetString(bytes).ShouldNotContain("p@ss-word");
        CredentialFileFormat.Decode(bytes, new XorProtector()).ShouldBe(("p@ss-word", createdAt));
    }

    [Fact]
    public void File_provider_reads_db_app_cred_from_the_config_directory()
    {
        var paths = new YourPosPaths(_data.Path);
        Directory.CreateDirectory(paths.ConfigDirectory);
        File.WriteAllBytes(Path.Combine(paths.ConfigDirectory, "db-app.cred"),
            CredentialFileFormat.Encode("app-secret", DateTimeOffset.UnixEpoch, new XorProtector()));

        new ProtectedFileCredentialProvider(paths, new XorProtector()).GetPassword(DatabaseCredentialKind.App).ShouldBe("app-secret");
    }

    [Fact]
    public void Missing_or_corrupt_files_fail_as_unavailable_credentials_without_content()
    {
        var paths = new YourPosPaths(_data.Path);
        var provider = new ProtectedFileCredentialProvider(paths, new XorProtector());

        Should.Throw<DatabaseCredentialUnavailableException>(() => provider.GetPassword(DatabaseCredentialKind.App))
            .CredentialName.ShouldBe("db-app.cred");

        _data.Write("config/db-backup.cred", "garbage");
        Should.Throw<DatabaseCredentialUnavailableException>(() => provider.GetPassword(DatabaseCredentialKind.Backup))
            .Message.ShouldNotContain("garbage");

        // A valid magic/version with a corrupt created-at field is still "corrupt", not an unexpected crash.
        var corrupt = CredentialFileFormat.Encode("secret", DateTimeOffset.UnixEpoch, new XorProtector());
        BitConverter.GetBytes(long.MaxValue).CopyTo(corrupt, 5);
        File.WriteAllBytes(Path.Combine(paths.ConfigDirectory, "db-owner.cred"), corrupt);
        Should.Throw<DatabaseCredentialUnavailableException>(() => provider.GetPassword(DatabaseCredentialKind.Owner))
            .CredentialName.ShouldBe("db-owner.cred");
    }

    [Fact]
    public void Development_provider_reads_only_the_environment_variable()
    {
        var provider = new EnvironmentCredentialProvider(name => name == EnvironmentCredentialProvider.AppPasswordVariable ? "dev-pass" : null);

        provider.GetPassword(DatabaseCredentialKind.App).ShouldBe("dev-pass");
        Should.Throw<DatabaseCredentialUnavailableException>(() => provider.GetPassword(DatabaseCredentialKind.Owner))
            .CredentialName.ShouldBe("YOURPOS_DB_OWNER_PASSWORD");
    }

    [Fact]
    public void Environment_selects_the_credential_provider()
    {
        using var dev = ServiceFactory.Build(ServiceFactory.Config(), TestHostEnvironment.Development);
        dev.GetRequiredService<IDatabaseCredentialProvider>().ShouldBeOfType<EnvironmentCredentialProvider>();

        var services = new ServiceCollection().AddLogging();
        services.AddInfrastructure(ServiceFactory.Config(), TestHostEnvironment.Production);
        using var production = services.BuildServiceProvider();
        production.GetRequiredService<IDatabaseCredentialProvider>().ShouldBeOfType<ProtectedFileCredentialProvider>();
    }

    [Fact]
    public void Connection_target_is_built_from_options_and_described_without_the_credential()
    {
        var configuration = ServiceFactory.Config(new()
        {
            ["Database:Port"] = "5433",
            ["Database:Database"] = "yourpos",
            ["Database:LockTimeoutSeconds"] = "2",
            ["Database:IdleInTransactionTimeoutSeconds"] = "90",
        });
        var services = new ServiceCollection().AddLogging();
        services.AddInfrastructure(configuration, TestHostEnvironment.Development);
        services.AddSingleton<IDatabaseCredentialProvider>(new FixedCredentialProvider("pw-123"));
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<NpgsqlConnectionStringFactory>();

        using var dataSource = factory.CreateDataSource(null);
        var builder = new NpgsqlConnectionStringBuilder(dataSource.ConnectionString);
        builder.Host.ShouldBe("localhost");
        builder.Port.ShouldBe(5433);
        builder.Username.ShouldBe("yourpos_app");
        builder.Password.ShouldBeNull();
        builder.Timezone.ShouldBe("UTC");
        builder.SslMode.ShouldBe(SslMode.Disable);
        builder.IncludeErrorDetail.ShouldBeFalse();
        builder.Options.ShouldBe("-c lock_timeout=2000 -c idle_in_transaction_session_timeout=90000");

        factory.Describe().ShouldNotContain("pw-123");
        factory.Describe().ShouldContain("Port=5433");
    }

    private sealed class XorProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plaintext) => plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray();

        public byte[] Unprotect(byte[] protectedData) => Protect(protectedData);
    }

    private sealed class FixedCredentialProvider(string password) : IDatabaseCredentialProvider
    {
        public string GetPassword(DatabaseCredentialKind kind) => password;
    }
}
