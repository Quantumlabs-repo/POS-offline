using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Catalog;

/// <summary>The product detail; the average cost only for cost-visible users (P5-2).</summary>
internal sealed class GetProductDetailsHandler(ICatalogQueries queries, IStoreSettings settings, ICurrentUser currentUser)
    : IQueryHandler<GetProductDetailsQuery, ProductDetailsDto>
{
    private readonly ICatalogQueries _queries = queries;
    private readonly IStoreSettings _settings = settings;
    private readonly ICurrentUser _currentUser = currentUser;

    public async Task<Result<ProductDetailsDto>> HandleAsync(GetProductDetailsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var defaults = await _settings.GetInventoryDefaultsAsync(ct).ConfigureAwait(false);
        var details = await _queries.GetDetailsAsync(query.ProductId, defaults.DefaultMinStock, CostVisibility.CanSeeCost(_currentUser), ct)
            .ConfigureAwait(false);
        return details is null ? CatalogFailures.ProductNotFound : Result.Success(details);
    }
}
