using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using YourPOS.Application;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Audit;
using YourPOS.Infrastructure.Persistence.Health;
using YourPOS.Infrastructure.Persistence.Repositories;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Persistence;

public sealed class PersistenceCompositionTests
{
    public static TheoryData<string> Environments => [Microsoft.Extensions.Hosting.Environments.Development, Microsoft.Extensions.Hosting.Environments.Production];

    [Theory]
    [MemberData(nameof(Environments))]
    public void Container_validates_and_resolves_every_persistence_port(string environment)
    {
        using var provider = Build(new TestHostEnvironment(environment));
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetRequiredService<IUnitOfWork>().ShouldBeOfType<UnitOfWork>();
        services.GetRequiredService<IAuditTrail>().ShouldBeOfType<AuditTrail>();
        services.GetRequiredService<IIndependentAuditWriter>().ShouldBeOfType<IndependentAuditWriter>();
        services.GetRequiredService<IProductRepository>().ShouldBeOfType<ProductRepository>();
        services.GetRequiredService<IInventoryRepository>().ShouldBeOfType<InventoryRepository>();
        services.GetRequiredService<ICashSessionRepository>().ShouldBeOfType<CashSessionRepository>();
        services.GetRequiredService<ISaleRepository>().ShouldBeOfType<SaleRepository>();
        services.GetRequiredService<IDocumentNumberAllocator>().ShouldBeOfType<DocumentNumberAllocator>();
        services.GetRequiredService<ICheckoutDraftStore>().ShouldBeOfType<CheckoutDraftStore>();
        services.GetRequiredService<IDatabaseHealthCheck>().ShouldBeOfType<DatabaseHealthCheck>();
        services.GetRequiredService<IDatabaseIntegrityCheck>().ShouldBeOfType<DatabaseIntegrityCheck>();
    }

    [Fact]
    public void One_context_per_scope_and_a_fresh_one_per_scope()
    {
        using var provider = Build(TestHostEnvironment.Development);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var context = first.ServiceProvider.GetRequiredService<PosDbContext>();
        first.ServiceProvider.GetRequiredService<PosDbContext>().ShouldBeSameAs(context);
        second.ServiceProvider.GetRequiredService<PosDbContext>().ShouldNotBeSameAs(context);
        provider.GetRequiredService<IDbContextFactory<PosDbContext>>().CreateDbContext().ShouldNotBeSameAs(context);
    }

    [Fact]
    public void The_data_source_carries_no_password_and_the_app_role()
    {
        using var provider = Build(TestHostEnvironment.Development);

        var builder = new NpgsqlConnectionStringBuilder(provider.GetRequiredService<NpgsqlDataSource>().ConnectionString);
        builder.Password.ShouldBeNull();
        builder.Username.ShouldBe("yourpos_app");
        builder.Timezone.ShouldBe("UTC");
        builder.MaxPoolSize.ShouldBe(8);
        builder.Options.ShouldBe("-c lock_timeout=5000 -c idle_in_transaction_session_timeout=60000");
    }

    [Fact]
    public void The_password_bearing_connection_factory_is_gone()
    {
        // Review C1: nothing may build an app connection string that embeds the password.
        typeof(NpgsqlConnectionStringFactory).Assembly.GetTypes()
            .Where(type => type.Name is "DatabaseConnectionFactory" or "IDatabaseConnectionFactory")
            .ShouldBeEmpty();
        typeof(NpgsqlConnectionStringFactory).GetMethods()
            .Where(method => method.ReturnType == typeof(string) && method.Name != nameof(NpgsqlConnectionStringFactory.Describe)
                && method.DeclaringType == typeof(NpgsqlConnectionStringFactory))
            .ShouldBeEmpty();
    }

    private static ServiceProvider Build(IHostEnvironment environment)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddApplication();
        services.AddInfrastructure(ServiceFactory.Config(), environment);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
