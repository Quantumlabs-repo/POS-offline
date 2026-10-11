using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Catalog;

/// <summary>The checkout scan hot path (N2): one exact lookup, no settings read.</summary>
internal sealed class FindProductByBarcodeHandler(ICatalogQueries queries) : IQueryHandler<FindProductByBarcodeQuery, ProductLookupDto>
{
    private readonly ICatalogQueries _queries = queries;

    public async Task<Result<ProductLookupDto>> HandleAsync(FindProductByBarcodeQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        // The validator already rejected malformed input; this keeps the handler safe when called directly.
        var code = BarcodeValue.Create(query.Code);
        if (code.IsFailure)
        {
            return Error.Validation(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [nameof(FindProductByBarcodeQuery.Code)] = [CatalogErrors.InvalidBarcode],
            });
        }

        var product = await _queries.FindByBarcodeAsync(code.Value, ct).ConfigureAwait(false);
        return product is null
            ? Error.Create(ErrorCategory.NotFound, CatalogErrors.UnknownBarcode)
            : Result.Success(product);
    }
}
