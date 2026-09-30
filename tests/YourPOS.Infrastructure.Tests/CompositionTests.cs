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
    public async Task Phase1_placeholders_fail_clearly_except_the_independent_audit_writer()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config());
        using var scope = provider.CreateScope();
        var entry = new AuditEntry("permission.denied", "command", "X", new Dictionary<string, object?>());

        (await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(default)))
            .Message.ShouldContain("Phase 2");
        Should.Throw<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IAuditTrail>().Stage(entry));
        await Should.ThrowAsync<InvalidOperationException>(() => provider.GetRequiredService<ISecurityCounterWriter>()
            .WriteAsync(new SecurityCounterWrite("login", null, entry), default));
        await Should.NotThrowAsync(() => provider.GetRequiredService<IIndependentAuditWriter>().WriteAsync(entry, default));
    }
}
