using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Persistence;

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>One dispatch scope of the real container: the scoped context, unit of work and ports, as a handler sees them.</summary>
public sealed class PosScope(AsyncServiceScope scope) : IAsyncDisposable
{
    public PosDbContext Context => Get<PosDbContext>();

    public IUnitOfWork UnitOfWork => Get<IUnitOfWork>();

    public IProductRepository Products => Get<IProductRepository>();

    public IInventoryRepository Inventory => Get<IInventoryRepository>();

    public ICashSessionRepository CashSessions => Get<ICashSessionRepository>();

    public ISaleRepository Sales => Get<ISaleRepository>();

    public IDocumentNumberAllocator Numbers => Get<IDocumentNumberAllocator>();

    public ICheckoutDraftStore Drafts => Get<ICheckoutDraftStore>();

    public IAuditTrail Audit => Get<IAuditTrail>();

    public IDatabaseIntegrityCheck Integrity => Get<IDatabaseIntegrityCheck>();

    public T Get<T>()
        where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    public ValueTask DisposeAsync() => scope.DisposeAsync();
}

public static class PosScopeExtensions
{
    public static PosScope Scope(this IServiceProvider services) => new(services.CreateAsyncScope());
}
