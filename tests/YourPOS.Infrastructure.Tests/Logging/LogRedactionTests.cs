using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Extensions.Logging;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Logging;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Logging;

[Collection(SerilogGlobalStateCollection.Name)]
public sealed class LogRedactionTests
{
    private const string Password = "hunter2-SECRET-VALUE";
    private const string Token = "tok-4f9e-SECRET";
    private const string ConnectionString = "Host=localhost;Port=5432;Database=yourpos;Username=yourpos_app;Password=" + Password;

    [Fact]
    public void Scalar_properties_named_like_secrets_are_masked()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Login attempt {Username} {Password} {AccessToken} {Pin}", "bob", Password, Token, "1234");

        var json = sink.RenderAll();
        json.ShouldNotContain(Password);
        json.ShouldNotContain(Token);
        json.ShouldNotContain("1234");
        json.ShouldContain("\"Password\":\"***\"");
        json.ShouldContain("\"Username\":\"bob\"");
    }

    [Fact]
    public void Destructured_objects_mask_sensitive_members_without_calling_their_getters()
    {
        var (logger, sink) = CreateLogger();
        var command = new LoginCommandLike("bob", Password, new ConnectionInfoLike(ConnectionString, "yourpos"), Token);

        logger.Information("Handling {@Command}", command);

        var json = sink.RenderAll();
        json.ShouldNotContain(Password);
        json.ShouldNotContain(Token);
        json.ShouldContain("\"Username\":\"bob\"");
        json.ShouldContain("\"Database\":\"yourpos\"");
        command.PasswordReads.ShouldBe(0);
    }

    [Fact]
    public void Dictionaries_and_connection_strings_inside_text_are_masked()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Settings {Settings} target {Target}",
            new Dictionary<string, string> { ["ClientSecret"] = Token, ["Mode"] = "full" },
            ConnectionString);

        var json = sink.RenderAll();
        json.ShouldNotContain(Password);
        json.ShouldNotContain(Token);
        json.ShouldContain("full");
        json.ShouldContain("Host=localhost");
    }

    [Fact]
    public void Microsoft_logging_scopes_and_arguments_are_masked()
    {
        var (logger, sink) = CreateLogger();
        using var factory = new SerilogLoggerFactory(logger);
        var msLogger = factory.CreateLogger("Test");

        using (msLogger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = "c-1", ["RefreshToken"] = Token }))
        {
            msLogger.LogWarning("Connecting with {ConnectionString} as {User}", ConnectionString, "yourpos_app");
        }

        var json = sink.RenderAll();
        json.ShouldNotContain(Password);
        json.ShouldNotContain(Token);
        json.ShouldContain("\"CorrelationId\":\"c-1\"");
    }

    [Fact]
    public void Events_carry_utc_timestamp_machine_and_version()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Hello");

        var json = sink.RenderAll();
        json.ShouldMatch("\"@t\":\"[^\"]+Z\"");
        json.ShouldContain("\"MachineName\":");
        json.ShouldContain($"\"{YourPosLogging.AppVersionProperty}\":");
    }

    [Fact]
    public async Task Configured_host_writes_redacted_compact_json_file()
    {
        using var data = new TempDirectory();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { [YourPosPaths.DataRootKey] = data.Path });
        builder.AddYourPosLogging();
        builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);

        using (var host = builder.Build())
        {
            await host.StartAsync(TestContext.Current.CancellationToken);
            host.Services.GetRequiredService<ILogger<LogRedactionTests>>()
                .LogInformation("Configured with {ConnectionString} and {Password}", ConnectionString, Password);
            await host.StopAsync(TestContext.Current.CancellationToken);
        }

        var files = Directory.GetFiles(Path.Combine(data.Path, "logs"), "yourpos-*.log");
        files.Length.ShouldBe(1);
        var content = await File.ReadAllTextAsync(files[0], TestContext.Current.CancellationToken);
        content.ShouldContain("Configured with");
        content.ShouldNotContain(Password);
        content.ShouldContain("\"SourceContext\":");
    }

    private static (Logger Logger, InMemorySink Sink) CreateLogger()
    {
        var sink = new InMemorySink();
        var configuration = new LoggerConfiguration();
        YourPosLogging.ConfigureCore(configuration, new LoggingLevelSwitch(), new LoggingOptions(), services: null);
        return (configuration.WriteTo.Sink(sink).CreateLogger(), sink);
    }

    private sealed class LoginCommandLike(string username, string password, ConnectionInfoLike connection, string apiToken)
    {
        public string Username { get; } = username;

        public string Password
        {
            get
            {
                PasswordReads++;
                return password;
            }
        }

        public ConnectionInfoLike Connection { get; } = connection;

        public string ApiToken { get; } = apiToken;

        public int PasswordReads { get; private set; }
    }

    private sealed record ConnectionInfoLike(string ConnectionString, string Database);
}
