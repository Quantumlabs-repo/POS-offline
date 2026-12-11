using System.Text.RegularExpressions;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Validation;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Structural checks of the first-run wizard (DEPLOYMENT.md §7 steps 2–3): Owner username/display name/language,
/// password present (the policy, which needs no database but belongs with the other password checks, runs in the
/// handler), and the store setup — name 1–200, address/phone ≤ 200, a resolvable time zone, languages en/ar, currency
/// code <c>^[A-Z]{3}$</c>, symbol 1–8, minor units 0–3, one-character separators that differ, strictly ascending
/// positive cash denominations. Field names are dotted paths (e.g. <c>Setup.Currency.Code</c>).
/// </summary>
internal sealed partial class CreateInitialOwnerValidator : IValidator<CreateInitialOwnerCommand>
{
    public const int StoreTextMaxLength = 200;
    public const int CurrencySymbolMaxLength = 8;
    public const int MaxMinorUnits = 3;

    public void Validate(CreateInitialOwnerCommand instance, ValidationErrors errors)
    {
        if (Username.Create(instance.Username).IsFailure)
        {
            errors.Add(nameof(CreateInitialOwnerCommand.Username), IdentityErrorCodes.InvalidUsername);
        }

        if (!IdentityRules.IsValidDisplayName(instance.DisplayName))
        {
            errors.Add(nameof(CreateInitialOwnerCommand.DisplayName), IdentityErrorCodes.InvalidDisplayName);
        }

        if (!IdentityRules.IsValidPreferredLanguage(instance.PreferredLanguage))
        {
            errors.Add(nameof(CreateInitialOwnerCommand.PreferredLanguage), IdentityErrorCodes.UnsupportedLanguage);
        }

        if (instance.Password is null || instance.Password.IsEmpty)
        {
            errors.Add(nameof(CreateInitialOwnerCommand.Password), IdentityErrorCodes.PasswordTooShort);
        }
        else if (instance.Password.Length > MaximumSecretInputLength)
        {
            errors.Add(nameof(CreateInitialOwnerCommand.Password), IdentityErrorCodes.PasswordTooLong);
        }

        ValidateSetup(instance.Setup, errors);
    }

    private static void ValidateSetup(InitialBusinessSetup? setup, ValidationErrors errors)
    {
        const string Prefix = nameof(CreateInitialOwnerCommand.Setup);
        if (setup is null)
        {
            errors.Add(Prefix, IdentityErrorCodes.InvalidStoreSetup);
            return;
        }

        if (!UiLanguages.IsSupported(setup.ReceiptLanguage))
        {
            errors.Add($"{Prefix}.{nameof(InitialBusinessSetup.ReceiptLanguage)}", IdentityErrorCodes.UnsupportedLanguage);
        }

        ValidateStore(setup.Store, $"{Prefix}.{nameof(InitialBusinessSetup.Store)}", errors);
        ValidateCurrency(setup.Currency, $"{Prefix}.{nameof(InitialBusinessSetup.Currency)}", errors);
    }

    private static void ValidateStore(StoreSettings? store, string prefix, ValidationErrors errors)
    {
        if (store is null)
        {
            errors.Add(prefix, IdentityErrorCodes.InvalidStoreSetup);
            return;
        }

        if (!TextRules.HasTrimmedLength(store.Name, 1, StoreTextMaxLength) || store.Name.Any(char.IsControl))
        {
            errors.Add($"{prefix}.{nameof(StoreSettings.Name)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (!IsOptionalText(store.Address))
        {
            errors.Add($"{prefix}.{nameof(StoreSettings.Address)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (!IsOptionalText(store.Phone))
        {
            errors.Add($"{prefix}.{nameof(StoreSettings.Phone)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (string.IsNullOrWhiteSpace(store.TimeZone) || !TimeZoneInfo.TryFindSystemTimeZoneById(store.TimeZone, out _))
        {
            errors.Add($"{prefix}.{nameof(StoreSettings.TimeZone)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (!UiLanguages.IsSupported(store.DefaultUiLanguage))
        {
            errors.Add($"{prefix}.{nameof(StoreSettings.DefaultUiLanguage)}", IdentityErrorCodes.UnsupportedLanguage);
        }
    }

    private static void ValidateCurrency(CurrencySettings? currency, string prefix, ValidationErrors errors)
    {
        if (currency is null)
        {
            errors.Add(prefix, IdentityErrorCodes.InvalidStoreSetup);
            return;
        }

        if (currency.Code is null || !CurrencyCodePattern().IsMatch(currency.Code))
        {
            errors.Add($"{prefix}.{nameof(CurrencySettings.Code)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (!TextRules.HasTrimmedLength(currency.Symbol, 1, CurrencySymbolMaxLength) || currency.Symbol.Any(char.IsControl))
        {
            errors.Add($"{prefix}.{nameof(CurrencySettings.Symbol)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (!Enum.IsDefined(currency.SymbolPosition))
        {
            errors.Add($"{prefix}.{nameof(CurrencySettings.SymbolPosition)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (currency.MinorUnits is < 0 or > MaxMinorUnits)
        {
            errors.Add($"{prefix}.{nameof(CurrencySettings.MinorUnits)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        var decimalOk = IsSeparator(currency.DecimalSeparator);
        var groupOk = IsSeparator(currency.GroupSeparator);
        if (!decimalOk)
        {
            errors.Add($"{prefix}.{nameof(CurrencySettings.DecimalSeparator)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (!groupOk || (decimalOk && string.Equals(currency.DecimalSeparator, currency.GroupSeparator, StringComparison.Ordinal)))
        {
            errors.Add($"{prefix}.{nameof(CurrencySettings.GroupSeparator)}", IdentityErrorCodes.InvalidStoreSetup);
        }

        if (currency.CashDenominations is { } denominations && !IsStrictlyAscendingPositive(denominations))
        {
            errors.Add($"{prefix}.{nameof(CurrencySettings.CashDenominations)}", IdentityErrorCodes.InvalidStoreSetup);
        }
    }

    private static bool IsOptionalText(string? value)
        => value is null || (value.Trim().Length <= StoreTextMaxLength && !value.Any(char.IsControl));

    private static bool IsSeparator(string? value) => value is { Length: 1 } && !char.IsControl(value[0]) && !char.IsDigit(value[0]);

    private static bool IsStrictlyAscendingPositive(IReadOnlyList<decimal> values)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] <= 0m || (i > 0 && values[i] <= values[i - 1]))
            {
                return false;
            }
        }

        return true;
    }

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CurrencyCodePattern();
}
