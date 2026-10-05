namespace YourPOS.Infrastructure.Errors;

/// <summary>
/// Maps known PostgreSQL unique-constraint names to specific error codes (ARCHITECTURE §13.2, for example
/// <c>ux_barcodes_code</c> → <c>Catalog.DuplicateBarcode</c>). Constraints without a user-facing meaning (document
/// numbers, ledger double-posting) stay unmapped and become the generic <c>Concurrency.Conflict</c>.
/// Every mapped code needs an <c>Error.{Code}</c> resource key in both languages.
/// </summary>
public sealed class UniqueConstraintErrorMap
{
    private readonly Dictionary<string, string> _codes;

    public UniqueConstraintErrorMap()
        : this([])
    {
    }

    public UniqueConstraintErrorMap(IEnumerable<KeyValuePair<string, string>> constraintCodes)
    {
        ArgumentNullException.ThrowIfNull(constraintCodes);
        _codes = new Dictionary<string, string>(constraintCodes, StringComparer.Ordinal);
    }

    /// <summary>The DATABASE.md unique constraints whose violation is a user-facing conflict (Phase 2 schema).</summary>
    public static IReadOnlyDictionary<string, string> DefaultCodes { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ux_barcodes_code"] = PersistenceConflictCodes.DuplicateBarcode,
        ["ux_products_sku_ci"] = PersistenceConflictCodes.DuplicateSku,
        ["ux_categories_name_ci"] = PersistenceConflictCodes.DuplicateCategoryName,
        ["ux_suppliers_name_ci"] = PersistenceConflictCodes.DuplicateSupplierName,
        ["ux_purchases_supplier_id_invoice_ref"] = PersistenceConflictCodes.DuplicateSupplierInvoice,
        ["ux_expense_categories_name_ci"] = PersistenceConflictCodes.DuplicateExpenseCategoryName,
        ["ux_users_username_ci"] = PersistenceConflictCodes.DuplicateUsername,
        ["ux_roles_name_ci"] = PersistenceConflictCodes.DuplicateRoleName,
        ["ux_cash_sessions_single_open"] = PersistenceConflictCodes.CashSessionAlreadyOpen,
    };

    public static UniqueConstraintErrorMap CreateDefault() => new(DefaultCodes);

    public bool TryGetCode(string? constraintName, out string code)
    {
        if (constraintName is not null && _codes.TryGetValue(constraintName, out var mapped))
        {
            code = mapped;
            return true;
        }

        code = string.Empty;
        return false;
    }
}
