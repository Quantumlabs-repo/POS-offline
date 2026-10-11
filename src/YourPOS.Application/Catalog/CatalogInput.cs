using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Validation;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Search;

namespace YourPOS.Application.Catalog;

/// <summary>
/// Shared structural checks and parsing for the catalog validators and handlers (field codes per ARCHITECTURE §9.2).
/// The validators run first, so the handlers' parsing helpers only see input that already passed these checks.
/// </summary>
internal static class CatalogInput
{
    public static void ValidateProductName(string? name, string field, ValidationErrors errors)
    {
        if (!TextRules.HasTrimmedLength(name, 1, Product.NameMaxLength))
        {
            errors.Add(field, CatalogErrors.InvalidName);
        }
    }

    public static void ValidateCategoryName(string? name, string field, ValidationErrors errors)
    {
        if (!TextRules.HasTrimmedLength(name, 1, Category.NameMaxLength))
        {
            errors.Add(field, CatalogErrors.InvalidName);
        }
    }

    /// <summary>A blank SKU means "no SKU"; anything else must be a valid <see cref="Sku"/>.</summary>
    public static void ValidateSku(string? sku, string field, ValidationErrors errors)
    {
        if (TextRules.NullIfBlank(sku) is { } value && Sku.Create(value).IsFailure)
        {
            errors.Add(field, CatalogErrors.InvalidSku);
        }
    }

    public static void ValidateBarcode(string? code, string field, ValidationErrors errors)
    {
        if (BarcodeValue.Create(code).IsFailure)
        {
            errors.Add(field, CatalogErrors.InvalidBarcode);
        }
    }

    public static void ValidatePrice(decimal price, string field, ValidationErrors errors)
    {
        if (price < 0m || !Money.IsValid(price))
        {
            errors.Add(field, CatalogErrors.InvalidPrice);
        }
    }

    public static void ValidateTaxRate(decimal? rate, string field, ValidationErrors errors)
    {
        if (rate is { } value && !Percentage.IsValid(value))
        {
            errors.Add(field, CatalogErrors.InvalidTaxRate);
        }
    }

    public static void ValidateMinStock(decimal? minStock, string field, ValidationErrors errors)
    {
        if (minStock is { } value && (value < 0m || !Quantity.IsValid(value)))
        {
            errors.Add(field, CatalogErrors.InvalidMinStock);
        }
    }

    public static void ValidateOptionalId(Guid? id, string field, ValidationErrors errors)
    {
        if (id == Guid.Empty)
        {
            errors.Add(field, ValidationCodes.Required);
        }
    }

    public static void ValidateId(Guid id, string field, ValidationErrors errors)
    {
        if (id == Guid.Empty)
        {
            errors.Add(field, ValidationCodes.Required);
        }
    }

    public static void ValidateDefined<TEnum>(TEnum value, string field, ValidationErrors errors)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            errors.Add(field, ValidationCodes.InvalidOption);
        }
    }

    public static void ValidateRange(int value, int min, int max, string field, ValidationErrors errors)
    {
        if (value < min || value > max)
        {
            errors.Add(field, ValidationCodes.OutOfRange);
        }
    }

    /// <summary>The validated SKU, or null for a blank one.</summary>
    public static Sku? ParseSku(string? sku)
        => TextRules.NullIfBlank(sku) is { } value ? Sku.Parse(value) : null;

    /// <summary>
    /// The search-normalized term (<see cref="SearchTextNormalizer"/>), or null when the input is blank or normalizes to
    /// nothing (only marks / tatweel).
    /// </summary>
    public static string? NormalizeTerm(string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return null;
        }

        var normalized = SearchTextNormalizer.Normalize(term);
        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>
    /// The product-edit preamble (P5-4, ARCHITECTURE §8 B6 "lock before load"): locks the product's
    /// <c>inventory_items</c> row <c>FOR UPDATE</c> FIRST, then loads the product, so an edit never makes a concurrent
    /// costed posting fail on the product's <c>xmin</c>. <c>Item</c> is null only for a data defect (no stock row).
    /// </summary>
    public static async Task<(Product? Product, InventoryItem? Item)> LockAndLoadProductAsync(
        IInventoryRepository inventory, IProductRepository products, Guid productId, CancellationToken ct)
    {
        var items = await inventory.GetForUpdateAsync([productId], ct).ConfigureAwait(false);
        var product = await products.GetAsync(productId, ct).ConfigureAwait(false);
        return (product, items.FirstOrDefault(item => item.ProductId == productId));
    }

    /// <summary>
    /// Checks that a category a product is being put into exists and is active (P5-1). Null when it may be used.
    /// </summary>
    public static async Task<Error?> CheckAssignableCategoryAsync(ICategoryRepository categories, Guid categoryId, CancellationToken ct)
    {
        var category = await categories.GetAsync(categoryId, ct).ConfigureAwait(false);
        if (category is null)
        {
            return CatalogFailures.CategoryNotFound;
        }

        return category.IsActive ? null : Error.Create(ErrorCategory.BusinessRule, CatalogErrors.CategoryInactive);
    }
}

/// <summary>The handler-level failures of the catalog module with their categories (ARCHITECTURE §13.1).</summary>
internal static class CatalogFailures
{
    public static Error ProductNotFound => Error.Create(ErrorCategory.NotFound, CatalogErrors.ProductNotFound);

    public static Error CategoryNotFound => Error.Create(ErrorCategory.NotFound, CatalogErrors.CategoryNotFound);

    public static Error DuplicateBarcode => Error.Create(ErrorCategory.Conflict, CatalogErrors.DuplicateBarcode);

    public static Error DuplicateSku => Error.Create(ErrorCategory.Conflict, CatalogErrors.DuplicateSku);

    public static Error DuplicateCategoryName => Error.Create(ErrorCategory.Conflict, CatalogErrors.DuplicateCategoryName);
}
