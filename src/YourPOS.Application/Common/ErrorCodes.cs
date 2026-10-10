namespace YourPOS.Application.Common;

/// <summary>
/// Cross-cutting error codes. Every public constant here must have an <c>Error.{Code}</c> resource key in both
/// <c>Strings.resx</c> and <c>Strings.ar.resx</c> (localization coverage gate, ARCHITECTURE §11.6).
/// Feature phases add their own codes in their module's error class.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "Validation.Failed";
    public const string NotAuthenticated = "Auth.NotAuthenticated";
    public const string Forbidden = "Auth.Forbidden";
    public const string OverrideRequired = "Auth.OverrideRequired";
    public const string SystemPrincipalNotAllowed = "Auth.SystemPrincipalNotAllowed";

    /// <summary>A [RequiresStepUp] command needs the user's own password first (SECURITY.md §6.5); Args: Permission.</summary>
    public const string StepUpRequired = "Auth.StepUpRequired";

    /// <summary>The session is locked; only unlock or logout is possible (SECURITY.md §6.2).</summary>
    public const string SessionLocked = "Auth.SessionLocked";

    /// <summary>The user must replace the temporary password before anything else (SECURITY.md §5.3).</summary>
    public const string PasswordChangeRequired = "Auth.PasswordChangeRequired";
    public const string LicenseRestricted = "License.Restricted";
    public const string LicenseFailure = "License.Failure";
    public const string DatabaseUnavailable = "Database.Unavailable";
    public const string ConcurrencyConflict = "Concurrency.Conflict";
    public const string ConfigurationInvalid = "Configuration.Invalid";
    public const string PrinterUnavailable = "Printer.Unavailable";
    public const string CashDrawerUnavailable = "CashDrawer.Unavailable";
    public const string PrinterDisabled = "Hardware.PrinterDisabled";
    public const string CashDrawerDisabled = "Hardware.CashDrawerDisabled";
    public const string DrawerRequiresPrinter = "Hardware.DrawerRequiresPrinter";
    public const string BackupFailed = "Backup.Failed";
    public const string Unexpected = "Unexpected";
}
