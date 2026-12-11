using YourPOS.Application.Common;
using YourPOS.Application.Validation;

namespace YourPOS.Application.Catalog;

// Structural validators of the catalog commands and queries (ARCHITECTURE §9.2): no database access, codes per field.

internal sealed class CreateProductCommandValidator : IValidator<CreateProductCommand>
{
    public void Validate(CreateProductCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateProductName(instance.Name, nameof(CreateProductCommand.Name), errors);
        CatalogInput.ValidateSku(instance.Sku, nameof(CreateProductCommand.Sku), errors);
        CatalogInput.ValidateOptionalId(instance.CategoryId, nameof(CreateProductCommand.CategoryId), errors);
        CatalogInput.ValidateDefined(instance.SaleUnit, nameof(CreateProductCommand.SaleUnit), errors);
        CatalogInput.ValidatePrice(instance.SalePrice, nameof(CreateProductCommand.SalePrice), errors);
        CatalogInput.ValidateTaxRate(instance.TaxRatePercent, nameof(CreateProductCommand.TaxRatePercent), errors);
        CatalogInput.ValidateMinStock(instance.MinStock, nameof(CreateProductCommand.MinStock), errors);
        if (instance.Barcodes is not null)
        {
            foreach (var code in instance.Barcodes)
            {
                CatalogInput.ValidateBarcode(code, nameof(CreateProductCommand.Barcodes), errors);
            }
        }
    }
}

internal sealed class UpdateProductCommandValidator : IValidator<UpdateProductCommand>
{
    public void Validate(UpdateProductCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateId(instance.ProductId, nameof(UpdateProductCommand.ProductId), errors);
        CatalogInput.ValidateProductName(instance.Name, nameof(UpdateProductCommand.Name), errors);
        CatalogInput.ValidateSku(instance.Sku, nameof(UpdateProductCommand.Sku), errors);
        CatalogInput.ValidateOptionalId(instance.CategoryId, nameof(UpdateProductCommand.CategoryId), errors);
        CatalogInput.ValidateDefined(instance.SaleUnit, nameof(UpdateProductCommand.SaleUnit), errors);
        CatalogInput.ValidateTaxRate(instance.TaxRatePercent, nameof(UpdateProductCommand.TaxRatePercent), errors);
        CatalogInput.ValidateMinStock(instance.MinStock, nameof(UpdateProductCommand.MinStock), errors);
    }
}

internal sealed class ChangeProductPriceCommandValidator : IValidator<ChangeProductPriceCommand>
{
    public void Validate(ChangeProductPriceCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateId(instance.ProductId, nameof(ChangeProductPriceCommand.ProductId), errors);
        CatalogInput.ValidatePrice(instance.NewSalePrice, nameof(ChangeProductPriceCommand.NewSalePrice), errors);
    }
}

internal sealed class SetProductActiveCommandValidator : IValidator<SetProductActiveCommand>
{
    public void Validate(SetProductActiveCommand instance, ValidationErrors errors)
        => CatalogInput.ValidateId(instance.ProductId, nameof(SetProductActiveCommand.ProductId), errors);
}

internal sealed class AddBarcodeCommandValidator : IValidator<AddBarcodeCommand>
{
    public void Validate(AddBarcodeCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateId(instance.ProductId, nameof(AddBarcodeCommand.ProductId), errors);
        CatalogInput.ValidateBarcode(instance.Code, nameof(AddBarcodeCommand.Code), errors);
    }
}

internal sealed class RemoveBarcodeCommandValidator : IValidator<RemoveBarcodeCommand>
{
    public void Validate(RemoveBarcodeCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateId(instance.ProductId, nameof(RemoveBarcodeCommand.ProductId), errors);
        CatalogInput.ValidateBarcode(instance.Code, nameof(RemoveBarcodeCommand.Code), errors);
    }
}

internal sealed class CreateCategoryCommandValidator : IValidator<CreateCategoryCommand>
{
    public void Validate(CreateCategoryCommand instance, ValidationErrors errors)
        => CatalogInput.ValidateCategoryName(instance.Name, nameof(CreateCategoryCommand.Name), errors);
}

internal sealed class UpdateCategoryCommandValidator : IValidator<UpdateCategoryCommand>
{
    public void Validate(UpdateCategoryCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateId(instance.CategoryId, nameof(UpdateCategoryCommand.CategoryId), errors);
        CatalogInput.ValidateCategoryName(instance.Name, nameof(UpdateCategoryCommand.Name), errors);
    }
}

internal sealed class SetCategoryActiveCommandValidator : IValidator<SetCategoryActiveCommand>
{
    public void Validate(SetCategoryActiveCommand instance, ValidationErrors errors)
        => CatalogInput.ValidateId(instance.CategoryId, nameof(SetCategoryActiveCommand.CategoryId), errors);
}

internal sealed class FindProductByBarcodeQueryValidator : IValidator<FindProductByBarcodeQuery>
{
    public void Validate(FindProductByBarcodeQuery instance, ValidationErrors errors)
        => CatalogInput.ValidateBarcode(instance.Code, nameof(FindProductByBarcodeQuery.Code), errors);
}

internal sealed class SearchProductsQueryValidator : IValidator<SearchProductsQuery>
{
    public void Validate(SearchProductsQuery instance, ValidationErrors errors)
        => CatalogInput.ValidateRange(instance.Limit, 1, Paging.MaxPageSize, nameof(SearchProductsQuery.Limit), errors);
}

internal sealed class GetProductDetailsQueryValidator : IValidator<GetProductDetailsQuery>
{
    public void Validate(GetProductDetailsQuery instance, ValidationErrors errors)
        => CatalogInput.ValidateId(instance.ProductId, nameof(GetProductDetailsQuery.ProductId), errors);
}

internal sealed class ListProductsQueryValidator : IValidator<ListProductsQuery>
{
    public void Validate(ListProductsQuery instance, ValidationErrors errors)
    {
        CatalogInput.ValidateRange(instance.Page, 1, int.MaxValue, nameof(ListProductsQuery.Page), errors);
        CatalogInput.ValidateRange(instance.PageSize, 1, Paging.MaxPageSize, nameof(ListProductsQuery.PageSize), errors);
        CatalogInput.ValidateDefined(instance.Status, nameof(ListProductsQuery.Status), errors);
        CatalogInput.ValidateDefined(instance.SortBy, nameof(ListProductsQuery.SortBy), errors);
        CatalogInput.ValidateDefined(instance.Direction, nameof(ListProductsQuery.Direction), errors);
    }
}
