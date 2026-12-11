using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Catalog;

/// <summary>All categories in name order with their product counts.</summary>
internal sealed class ListCategoriesHandler(ICatalogQueries queries) : IQueryHandler<ListCategoriesQuery, IReadOnlyList<CategoryDto>>
{
    private readonly ICatalogQueries _queries = queries;

    public async Task<Result<IReadOnlyList<CategoryDto>>> HandleAsync(ListCategoriesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var categories = await _queries.ListCategoriesAsync(query.IncludeInactive, ct).ConfigureAwait(false);
        return Result.Success(categories);
    }
}
