using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Tests.TestSupport;
using YourPOS.Infrastructure.Time;

namespace YourPOS.Infrastructure.Tests;

public sealed class CompositionTests
{
    [Fact]
    public void Development_container_builds_with_scope_and_build_validation()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddApplication();
        services.AddInfrastructure(ServiceFactory.Config(), TestHostEnvironment.Development);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        provider.GetRequiredService<IClock>().ShouldBeOfType<SystemClock>();
        provider.GetRequiredService<TimeProvider>().ShouldBe(TimeProvider.System);
        scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ShouldNotBeNull();
    }

    [Fact]
    public async Task Security_counter_writer_placeholder_fails_clearly_until_phase_4()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config());
        var entry = new AuditEntry("user.login_failed", "user", null, new Dictionary<string, object?>());

        (await Should.ThrowAsync<InvalidOperationException>(() => provider.GetRequiredService<ISecurityCounterWriter>()
            .WriteAsync(new SecurityCounterWrite("login", null, entry), default))).Message.ShouldContain("Phase 4");
    }
}
