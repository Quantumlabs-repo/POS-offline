using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Expenses;

namespace YourPOS.Infrastructure.Errors;

/// <summary>
/// Error codes produced when the database (unique constraints, routines.sql triggers) rejects a change that the handler
/// should normally have caught first. Existing Domain codes are reused; the others follow the <c>Module.Reason</c>
/// convention and need <c>Error.{Code}</c> resource keys (and, when a feature phase adds the handler check, a constant
/// in that module's error class).
/// </summary>
public static class PersistenceConflictCodes
{
    public const string DuplicateBarcode = CatalogErrors.DuplicateBarcode;
    public const string DuplicateSku = "Catalog.DuplicateSku";
    public const string DuplicateCategoryName = "Catalog.DuplicateCategoryName";
    public const string DuplicateSupplierName = "Partners.DuplicateSupplierName";
    public const string DuplicateSupplierInvoice = "Purchasing.DuplicateSupplierInvoice";
    public const string DuplicateExpenseCategoryName = "Expenses.DuplicateCategoryName";
    public const string DuplicateUsername = "Identity.DuplicateUsername";
    public const string DuplicateRoleName = "Identity.DuplicateRoleName";
    public const string CashSessionAlreadyOpen = "Cash.SessionAlreadyOpen";

    /// <summary>YP001 <c>cash_session_closed</c>.</summary>
    public const string CashSessionClosed = CashErrors.SessionClosed;

    /// <summary>YP002 <c>cash_session_invalid_change</c>.</summary>
    public const string CashSessionInvalidChange = "Cash.SessionInvalidChange";

    /// <summary>YP003 <c>expense_already_voided</c>.</summary>
    public const string ExpenseAlreadyVoided = ExpensesErrors.AlreadyVoided;

    /// <summary>YP004 <c>expense_invalid_change</c>.</summary>
    public const string ExpenseInvalidChange = "Expenses.InvalidChange";

    /// <summary>YP005 <c>owner_invariant</c>: at least one active Owner must remain (SECURITY.md §7.3).</summary>
    public const string OwnerInvariant = "Identity.LastActiveOwner";

    /// <summary>
    /// SQLSTATE 55P03 <c>lock_not_available</c>: a row lock was not granted within the session <c>lock_timeout</c> (or a
    /// <c>NOWAIT</c> lock was refused). Another command holds the row; retrying shortly is safe, nothing was written.
    /// </summary>
    public const string LockTimeout = "Persistence.LockTimeout";
}
