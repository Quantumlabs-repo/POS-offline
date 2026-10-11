using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Validation;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Inventory;

// Structural validators of the inventory commands and queries (ARCHITECTURE §9.2): no database access, codes per field.

internal sealed class AdjustStockCommandValidator : IValidator<AdjustStockCommand>
{
    public void Validate(AdjustStockCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateId(instance.ProductId, nameof(AdjustStockCommand.ProductId), errors);
        if (!Enum.IsDefined(instance.Kind))
        {
            errors.Add(nameof(AdjustStockCommand.Kind), ValidationCodes.InvalidOption);
            return;
        }

        var isInitial = instance.Kind == StockAdjustmentKind.InitialStock;
        var quantityInRange = instance.Kind == StockAdjustmentKind.CountedQuantity ? instance.Quantity >= 0m : instance.Quantity > 0m;
        if (!quantityInRange || !Quantity.IsValid(instance.Quantity))
        {
            errors.Add(nameof(AdjustStockCommand.Quantity), InventoryErrors.InvalidQuantity);
        }

        if (isInitial)
        {
            if (instance.UnitCost is not { } unitCost)
            {
                errors.Add(nameof(AdjustStockCommand.UnitCost), InventoryErrors.UnitCostRequired);
            }
            else if (unitCost < 0m || !Money.IsValid(unitCost))
            {
                errors.Add(nameof(AdjustStockCommand.UnitCost), InventoryErrors.InvalidUnitCost);
            }
        }
        else if (instance.UnitCost is not null)
        {
            errors.Add(nameof(AdjustStockCommand.UnitCost), InventoryErrors.UnitCostNotAllowed);
        }

        var reason = TextRules.NullIfBlank(instance.Reason);
        if (reason is null && !isInitial)
        {
            errors.Add(nameof(AdjustStockCommand.Reason), InventoryErrors.ReasonRequired);
        }
        else if (reason is { Length: > StockMovement.ReasonMaxLength })
        {
            errors.Add(nameof(AdjustStockCommand.Reason), InventoryErrors.ReasonTooLong);
        }
    }
}

internal sealed class RebuildInventoryCacheCommandValidator : IValidator<RebuildInventoryCacheCommand>
{
    public void Validate(RebuildInventoryCacheCommand instance, ValidationErrors errors)
    {
        if (instance.ProductIds is not { } ids)
        {
            return;
        }

        if (ids.Count > InventoryInput.MaxRebuildProductIds)
        {
            errors.Add(nameof(RebuildInventoryCacheCommand.ProductIds), ValidationCodes.OutOfRange);
        }

        if (ids.Contains(Guid.Empty))
        {
            errors.Add(nameof(RebuildInventoryCacheCommand.ProductIds), ValidationCodes.Required);
        }
    }
}

internal sealed class CorrectAverageCostCommandValidator : IValidator<CorrectAverageCostCommand>
{
    public void Validate(CorrectAverageCostCommand instance, ValidationErrors errors)
    {
        CatalogInput.ValidateId(instance.ProductId, nameof(CorrectAverageCostCommand.ProductId), errors);
        if (instance.NewAverageCost < 0m
            || !Money.IsValid(decimal.Round(instance.NewAverageCost, Money.MaxScale, MidpointRounding.AwayFromZero)))
        {
            errors.Add(nameof(CorrectAverageCostCommand.NewAverageCost), InventoryErrors.InvalidUnitCost);
        }

        if (!TextRules.HasTrimmedLength(instance.Reason, InventoryInput.CorrectionReasonMinLength, InventoryInput.CorrectionReasonMaxLength))
        {
            errors.Add(nameof(CorrectAverageCostCommand.Reason), InventoryErrors.CorrectionReasonInvalid);
        }
    }
}

internal sealed class GetStockLevelsQueryValidator : IValidator<GetStockLevelsQuery>
{
    public void Validate(GetStockLevelsQuery instance, ValidationErrors errors)
    {
        CatalogInput.ValidateRange(instance.Page, 1, int.MaxValue, nameof(GetStockLevelsQuery.Page), errors);
        CatalogInput.ValidateRange(instance.PageSize, 1, Paging.MaxPageSize, nameof(GetStockLevelsQuery.PageSize), errors);
    }
}

internal sealed class GetLowStockQueryValidator : IValidator<GetLowStockQuery>
{
    public void Validate(GetLowStockQuery instance, ValidationErrors errors)
        => CatalogInput.ValidateRange(instance.Limit, 1, Paging.MaxPageSize, nameof(GetLowStockQuery.Limit), errors);
}

internal sealed class GetStockMovementsQueryValidator : IValidator<GetStockMovementsQuery>
{
    public void Validate(GetStockMovementsQuery instance, ValidationErrors errors)
    {
        CatalogInput.ValidateRange(instance.Page, 1, int.MaxValue, nameof(GetStockMovementsQuery.Page), errors);
        CatalogInput.ValidateRange(instance.PageSize, 1, Paging.MaxPageSize, nameof(GetStockMovementsQuery.PageSize), errors);
        if (instance.From is { } from && instance.To is { } to && from >= to)
        {
            errors.Add(nameof(GetStockMovementsQuery.To), ValidationCodes.OutOfRange);
        }

        if (instance.Types is { } types && types.Any(type => !Enum.IsDefined(type)))
        {
            errors.Add(nameof(GetStockMovementsQuery.Types), ValidationCodes.InvalidOption);
        }
    }
}
