namespace YourPOS.Application.Licensing;

public static partial class RestrictedModePolicy
{
    private const RestrictedModeClassification Allow = RestrictedModeClassification.AllowedInRestricted;
    private const RestrictedModeClassification Block = RestrictedModeClassification.BlockedInRestricted;

    // LICENSING.md §6.2, row by row. Applies to Restricted and Invalid (D7). Keep the key set equal to the doc.
    private static readonly Dictionary<string, RestrictedModeClassification> ClassificationTable = new(StringComparer.Ordinal)
    {
        // Identity
        ["LoginCommand"] = Allow,
        ["LogoutCommand"] = Allow,
        ["LockSessionCommand"] = Allow,
        ["UnlockSessionCommand"] = Allow,
        ["ChangeOwnPasswordCommand"] = Allow,
        ["ChangeOwnLanguageCommand"] = Allow,
        ["RecoverOwnerPasswordCommand"] = Allow,
        ["RegenerateRecoveryCodeCommand"] = Allow,
        ["RequestOverrideCommand"] = Allow,
        ["CreateInitialOwnerCommand"] = Allow,
        ["ResetUserPasswordCommand"] = Allow,
        ["UnlockUserCommand"] = Allow,
        ["DisableUserCommand"] = Allow,
        ["EnableUserCommand"] = Block,
        ["CreateUserCommand"] = Block,
        ["UpdateUserCommand"] = Block,
        ["UpdateRolePermissionsCommand"] = Block,

        // Licensing
        ["InstallInitialLicenseCommand"] = Allow,
        ["InstallLicenseCommand"] = Allow,
        ["RequestClockResetCommand"] = Allow,
        ["ApplyClockResetTokenCommand"] = Allow,
        ["ConfirmSystemDateCommand"] = Allow,

        // Backup
        ["CreateBackupCommand"] = Allow,
        ["ValidateBackupCommand"] = Allow,
        ["RestoreBackupCommand"] = Block,
        ["DiscardPreviousDatabaseCommand"] = Block,

        // Reporting, Diagnostics
        ["ExportReportCommand"] = Allow,
        ["RunIntegrityCheckCommand"] = Allow,

        // Cash
        ["CloseCashSessionCommand"] = Allow,
        ["OpenCashSessionCommand"] = Block,
        ["RecordCashMovementCommand"] = Block,
        ["OpenDrawerCommand"] = Allow,
        ["TriggerCashDrawerCommand"] = Allow,

        // Settings
        ["UpdateMachineSettingsCommand"] = Allow,
        ["TestPrintCommand"] = Allow,
        ["TestCashDrawerCommand"] = Allow,
        ["UpdateStoreProfileCommand"] = Block,
        ["UpdateCurrencySettingsCommand"] = Block,
        ["UpdateTaxSettingsCommand"] = Block,
        ["UpdateReceiptSettingsCommand"] = Block,
        ["UpdateInventoryDefaultsCommand"] = Block,
        ["UpdateSecuritySettingsCommand"] = Block,

        // Sales
        ["PrintReceiptCommand"] = Allow,
        ["ReprintReceiptCommand"] = Allow,
        ["VoidCartCommand"] = Allow,
        ["VoidCheckoutDraftCommand"] = Allow,
        ["ClearCartCommand"] = Allow,
        ["SaveCheckoutDraftCommand"] = Allow,
        ["CompleteSaleCommand"] = Block,

        // Returns
        ["PrintReturnReceiptCommand"] = Allow,
        ["ProcessReturnCommand"] = Block,

        // Purchasing
        ["ReceivePurchaseCommand"] = Block,

        // Inventory
        ["AdjustStockCommand"] = Block,
        ["RebuildInventoryCacheCommand"] = Block,
        ["CorrectAverageCostCommand"] = Block,

        // Catalog
        ["CreateProductCommand"] = Block,
        ["UpdateProductCommand"] = Block,
        ["ChangeProductPriceCommand"] = Block,
        ["SetProductActiveCommand"] = Block,
        ["AddBarcodeCommand"] = Block,
        ["RemoveBarcodeCommand"] = Block,
        ["CreateCategoryCommand"] = Block,
        ["UpdateCategoryCommand"] = Block,
        ["SetCategoryActiveCommand"] = Block,

        // Partners
        ["CreateCustomerCommand"] = Block,
        ["UpdateCustomerCommand"] = Block,
        ["CreateSupplierCommand"] = Block,
        ["UpdateSupplierCommand"] = Block,
        ["SetSupplierActiveCommand"] = Block,

        // Expenses
        ["CreateExpenseCommand"] = Block,
        ["VoidExpenseCommand"] = Block,
        ["CreateExpenseCategoryCommand"] = Block,
        ["UpdateExpenseCategoryCommand"] = Block,
        ["SetExpenseCategoryActiveCommand"] = Block,
    };
}
