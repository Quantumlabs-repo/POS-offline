namespace YourPOS.Infrastructure.Persistence;

/// <summary>The physical value types of DATABASE.md §2.3.</summary>
public static class ColumnTypes
{
    public const string Money = "numeric(19,4)";
    public const string Quantity = "numeric(18,3)";
    public const string Percentage = "numeric(7,4)";
    public const string Text = "text";
    public const string Jsonb = "jsonb";
    public const string RowVersion = "xid";
}
