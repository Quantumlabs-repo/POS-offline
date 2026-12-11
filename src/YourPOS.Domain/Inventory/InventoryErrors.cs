namespace YourPOS.Domain.Inventory;

/// <summary>Inventory error codes. Each has an <c>Error.{Code}</c> resource key in both languages.</summary>
public static class InventoryErrors
{
    /// <summary>The movement would leave stock below zero where D3 forbids it (args: productId, quantityOnHand, quantityChange).</summary>
    public const string NegativeStockNotAllowed = "Inventory.NegativeStockNotAllowed";
    public const string ReasonRequired = "Inventory.ReasonRequired";
    public const string ReasonTooLong = "Inventory.ReasonTooLong";

    /// <summary><c>INITIAL_STOCK</c> is allowed only while the product has no movements (DATABASE.md §3.2).</summary>
    public const string InitialStockNotAllowed = "Inventory.InitialStockNotAllowed";

    /// <summary><c>INITIAL_STOCK</c> requires a unit cost (U7).</summary>
    public const string UnitCostRequired = "Inventory.UnitCostRequired";

    /// <summary>A unit cost was given for a movement whose cost basis is the current average (ADJUSTMENT, DAMAGE).</summary>
    public const string UnitCostNotAllowed = "Inventory.UnitCostNotAllowed";

    /// <summary>Products sold by <c>EACH</c> take whole quantities only.</summary>
    public const string QuantityMustBeIntegral = "Inventory.QuantityMustBeIntegral";

    /// <summary>A stock quantity was zero, negative where a magnitude is expected, or outside numeric(18,3).</summary>
    public const string InvalidQuantity = "Inventory.InvalidQuantity";

    /// <summary>A cost was negative or outside numeric(19,4).</summary>
    public const string InvalidUnitCost = "Inventory.InvalidUnitCost";

    /// <summary>The corrected average cost equals the current one (DESIGN-SYSTEM §9.10).</summary>
    public const string CostUnchanged = "Inventory.CostUnchanged";

    /// <summary>The correction reason must be 3–200 characters (U14).</summary>
    public const string CorrectionReasonInvalid = "Inventory.CorrectionReasonInvalid";

    /// <summary>The product has no stock row (data defect; every product is created with one).</summary>
    public const string StockRecordMissing = "Inventory.StockRecordMissing";
}
