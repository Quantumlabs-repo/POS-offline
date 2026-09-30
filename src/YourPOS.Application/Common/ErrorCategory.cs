namespace YourPOS.Application.Common;

/// <summary>Failure categories (ARCHITECTURE §13.1, CLAUDE.md §33). The UI presents each category differently (§13.3).</summary>
public enum ErrorCategory
{
    Validation,
    BusinessRule,
    NotFound,
    Conflict,
    Forbidden,
    DatabaseUnavailable,
    PrinterUnavailable,
    CashDrawerUnavailable,
    BackupFailure,
    LicenseFailure,
    LicenseRestricted,
    ConfigurationFailure,
    Unexpected,
}
