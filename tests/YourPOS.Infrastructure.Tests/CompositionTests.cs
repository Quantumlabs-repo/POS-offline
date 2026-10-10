using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Infrastructure.Persistence.Identity;
using YourPOS.Infrastructure.Persistence.Repositories;
using YourPOS.Infrastructure.Persistence.Settings;
using YourPOS.Infrastructure.Security;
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
    public void Identity_ports_resolve_to_the_persistence_adapters()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config());
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetRequiredService<ISecurityCounterWriter>().ShouldBeOfType<SecurityCounterWriter>();
        services.GetRequiredService<IUserRepository>().ShouldBeOfType<UserRepository>();
        services.GetRequiredService<IRoleRepository>().ShouldBeOfType<RoleRepository>();
        services.GetRequiredService<IOwnerRecoveryStore>().ShouldBeOfType<OwnerRecoveryStore>();
        services.GetRequiredService<IFirstRunSetupLock>().ShouldBeOfType<FirstRunSetupLock>();
        services.GetRequiredService<IIdentityQueries>().ShouldBeOfType<IdentityQueries>();
        services.GetRequiredService<IBusinessSettingsStore>().ShouldBeOfType<BusinessSettingsStore>();
        services.GetRequiredService<IPasswordHasher>().ShouldBeOfType<Pbkdf2PasswordHasher>();
    }
}
