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

    /// <summary>The command needs step-up re-authentication (SECURITY.md §6.5): re-enter your own password.</summary>
    public const string StepUpRequired = "Auth.StepUpRequired";
    public const string SystemPrincipalNotAllowed = "Auth.SystemPrincipalNotAllowed";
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
