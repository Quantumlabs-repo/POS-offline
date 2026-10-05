namespace YourPOS.Domain.Inventory;

/// <summary>Inventory error codes. Each needs an <c>Error.{Code}</c> resource key once a use case surfaces it.</summary>
public static class InventoryErrors
{
    /// <summary>The movement would leave stock below zero where D3 forbids it (args: productId, quantityOnHand, quantityChange).</summary>
    public const string NegativeStockNotAllowed = "Inventory.NegativeStockNotAllowed";
    public const string ReasonRequired = "Inventory.ReasonRequired";
    public const string ReasonTooLong = "Inventory.ReasonTooLong";
}
