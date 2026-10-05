namespace YourPOS.Domain.Inventory;

/// <summary>
/// Stock movement kinds (<c>stock_movements.movement_type</c>). Sign rule (<c>ck_stock_movements_sign</c>):
/// <see cref="Sale"/> and <see cref="Damage"/> negative; <see cref="Purchase"/>, <see cref="Return"/> and
/// <see cref="InitialStock"/> positive; <see cref="Adjustment"/> either sign, never zero.
/// </summary>
public enum StockMovementType
{
    Purchase,
    Sale,
    Return,
    Adjustment,
    Damage,
    InitialStock,
}
