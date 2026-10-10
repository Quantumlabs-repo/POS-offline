using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Gallery;

/// <summary>What the gallery's data-state selector shows in the sample grid (DESIGN-SYSTEM §11 states).</summary>
public enum GalleryDataState
{
    Populated,
    Loading,
    Empty,
    Error,
}

/// <summary>A money value shown in a <c>MoneyBox</c>/grid sample with the currency format it is rendered in.</summary>
public sealed record GalleryMoneySample(LocalizedText Label, decimal Amount, CurrencyFormat Format);

/// <summary>A quantity value shown in a <c>QuantityBox</c>/grid sample.</summary>
public sealed record GalleryQuantitySample(LocalizedText Label, decimal Quantity, int Decimals);

/// <summary>SAMPLE DATA: a grid row standing for user data (product names are literals on purpose, not resources).</summary>
public sealed record GalleryProductRow(string Name, string Sku, decimal Quantity, decimal UnitPrice, decimal LineTotal);

/// <summary>A badge sample: the label is a resource, the tone selects the variant.</summary>
public sealed record GalleryBadgeSample(LocalizedText Text, BadgeTone Tone);

/// <summary>An inline alert sample for one severity.</summary>
public sealed record GalleryAlertSample(StatusSeverity Severity, LocalizedText Title, LocalizedText Message);

/// <summary>A banner sample for one license-banner severity.</summary>
public sealed record GalleryBannerSample(LicenseBannerSeverity Severity, LocalizedText Message, bool IsDismissible);

/// <summary>A key-cap sample (untranslated key names) with its description.</summary>
public sealed record GalleryKeyHintSample(string Keys, LocalizedText Description);

/// <summary>A titled gallery section (anchor for the view and for the Windows visual review checklist).</summary>
public sealed record GallerySection(string Id, LocalizedText Title);

/// <summary>
/// The Debug-only component gallery (DESIGN-SYSTEM §14; Windows visual review): every control and state of the design
/// system with SAMPLE data, in one scrollable page, switchable between LTR and RTL. It holds no business logic and
/// touches no database. The destination is registered only in Debug builds by the composition root; this type itself
/// compiles in every configuration so the architecture tests see one shape.
/// </summary>
public sealed partial class ComponentGalleryViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly IStatusMessageService _status;
    private readonly LanguageSwitcher _languages;

    public ComponentGalleryViewModel(IDialogService dialogs, IStatusMessageService status, LanguageSwitcher languages)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(languages);
        _dialogs = dialogs;
        _status = status;
        _languages = languages;
    }

    public LocalizedText Title { get; } = LocalizedText.Of("Gallery.Title");

    public LocalizedText Intro { get; } = LocalizedText.Of("Gallery.Intro");

    public IReadOnlyList<GallerySection> Sections { get; } =
    [
        new("buttons", LocalizedText.Of("Gallery.Section.Buttons")),
        new("inputs", LocalizedText.Of("Gallery.Section.Inputs")),
        new("numbers", LocalizedText.Of("Gallery.Section.Numbers")),
        new("names", LocalizedText.Of("Gallery.Section.Names")),
        new("grid", LocalizedText.Of("Gallery.Section.Grid")),
        new("states", LocalizedText.Of("Gallery.Section.States")),
        new("badges", LocalizedText.Of("Gallery.Section.Badges")),
        new("alerts", LocalizedText.Of("Gallery.Section.Alerts")),
        new("banners", LocalizedText.Of("Gallery.Section.Banners")),
        new("keys", LocalizedText.Of("Gallery.Section.Keys")),
        new("dialogs", LocalizedText.Of("Gallery.Section.Dialogs")),
        new("status", LocalizedText.Of("Gallery.Section.Status")),
    ];

    // Buttons ---------------------------------------------------------------------------------------------------

    public LocalizedText PrimaryLabel { get; } = LocalizedText.Of("Gallery.Button.Primary");

    public LocalizedText SecondaryLabel { get; } = LocalizedText.Of("Gallery.Button.Secondary");

    public LocalizedText DangerLabel { get; } = LocalizedText.Of("Gallery.Button.Danger");

    public LocalizedText GhostLabel { get; } = LocalizedText.Of("Gallery.Button.Ghost");

    public LocalizedText DisabledLabel { get; } = LocalizedText.Of("Gallery.Button.Disabled");

    public LocalizedText BusyLabel { get; } = LocalizedText.Of("Gallery.Button.Busy");

    /// <summary>When true the sample "busy" button shows its busy glyph and ignores clicks.</summary>
    [ObservableProperty]
    private bool _isBusy;

    // Inputs ----------------------------------------------------------------------------------------------------

    public LocalizedText InputLabel { get; } = LocalizedText.Of("Gallery.Input.Label");

    public LocalizedText PlaceholderText { get; } = LocalizedText.Of("Gallery.Input.Placeholder");

    public LocalizedText ErrorLabel { get; } = LocalizedText.Of("Gallery.Input.ErrorLabel");

    public LocalizedText DisabledInputLabel { get; } = LocalizedText.Of("Gallery.Input.DisabledLabel");

    public LocalizedText ReadOnlyInputLabel { get; } = LocalizedText.Of("Gallery.Input.ReadOnlyLabel");

    public LocalizedText CodeInputLabel { get; } = LocalizedText.Of("Gallery.Input.CodeLabel");

    public LocalizedText SearchPlaceholder { get; } = LocalizedText.Of("Gallery.Search.Placeholder");

    /// <summary>The error shown under the "with error" field.</summary>
    public LocalizedText FieldError { get; } = LocalizedText.Of("Gallery.Input.Error");

    [ObservableProperty]
    private string _sampleText = string.Empty;

    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>SAMPLE DATA: a read-only value (a receipt number is a code, always LTR).</summary>
    public string ReadOnlyValue { get; } = "S-000123";

    /// <summary>SAMPLE DATA: the text of the "with error" and "disabled" fields (user data stand-ins, not UI copy).</summary>
    public string FilledValue { get; } = "x";

    /// <summary>SAMPLE DATA: a barcode, always LTR.</summary>
    public string BarcodeValue { get; } = "5449000000996";

    // Numbers ---------------------------------------------------------------------------------------------------

    /// <summary>SAMPLE DATA: a two-decimal currency (symbol first).</summary>
    public static CurrencyFormat TwoDecimalCurrency { get; } = new("USD", "$", CurrencySymbolPosition.Prefix, 2, ".", ",");

    /// <summary>SAMPLE DATA: a zero-decimal currency with a trailing Arabic symbol.</summary>
    public static CurrencyFormat ZeroDecimalCurrency { get; } = new("LBP", "ل.ل.", CurrencySymbolPosition.Suffix, 0, ".", ",");

    public IReadOnlyList<GalleryMoneySample> MoneySamples { get; } =
    [
        new(LocalizedText.Of("Gallery.Money.Zero"), 0m, TwoDecimalCurrency),
        new(LocalizedText.Of("Gallery.Money.Typical"), 1234.5m, TwoDecimalCurrency),
        new(LocalizedText.Of("Gallery.Money.Negative"), -42.75m, TwoDecimalCurrency),
        new(LocalizedText.Of("Gallery.Money.EightDigits"), 12345678.9m, TwoDecimalCurrency),
        new(LocalizedText.Of("Gallery.Money.ZeroDecimals"), 89000m, ZeroDecimalCurrency),
        new(LocalizedText.Of("Gallery.Money.ZeroDecimalsNegative"), -1500000m, ZeroDecimalCurrency),
        new(LocalizedText.Of("Gallery.Money.ZeroDecimalsEightDigits"), 98765432m, ZeroDecimalCurrency),
    ];

    public IReadOnlyList<GalleryQuantitySample> QuantitySamples { get; } =
    [
        new(LocalizedText.Of("Gallery.Quantity.Whole"), 3m, 0),
        new(LocalizedText.Of("Gallery.Quantity.Weighed"), 1.25m, 3),
        new(LocalizedText.Of("Gallery.Quantity.Negative"), -2m, 0),
        new(LocalizedText.Of("Gallery.Quantity.Large"), 12345678m, 0),
    ];

    // Names (SAMPLE DATA: user-entered text in mixed scripts) ---------------------------------------------------

    public IReadOnlyList<string> SampleProductNames { get; } =
    [
        "Coca-Cola 330 ml",
        "كوكا كولا ٣٣٠ مل (علبة)",
        "Pepsi Max (24 × 330 ml) — carton of twenty-four cans, limited edition spring flavour for the whole family",
        "حليب طازج كامل الدسم من مزارع البقاع، عبوة عائلية كبيرة ٢ لتر - المنتج الأصلي (1)",
        "Labneh Ksara 500 g (جبنة لبنة كسارة)",
        "Nescafé 3in1 ×20",
        "شاي ليبتون 100 كيس",
    ];

    // Grid ------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPopulated), nameof(IsLoading), nameof(IsEmpty), nameof(IsError))]
    private GalleryDataState _dataState = GalleryDataState.Populated;

    public bool IsPopulated => DataState == GalleryDataState.Populated;

    public bool IsLoading => DataState == GalleryDataState.Loading;

    public bool IsEmpty => DataState == GalleryDataState.Empty;

    public bool IsError => DataState == GalleryDataState.Error;

    /// <summary>SAMPLE DATA rows for the regular and the dense grid.</summary>
    public ObservableCollection<GalleryProductRow> Rows { get; } =
    [
        new("Coca-Cola 330 ml", "5449000000996", 3m, 1.5m, 4.5m),
        new("كوكا كولا ٣٣٠ مل (علبة)", "5449000000997", 12m, 0.85m, 10.2m),
        new("Labneh Ksara 500 g (جبنة لبنة كسارة)", "LBN-500", 1.25m, 6.4m, 8m),
        new("Pepsi Max (24 × 330 ml)", "PEPSI-24", 100m, 12345.67m, 1234567m),
        new("شاي ليبتون 100 كيس", "8712566", 2m, 3.2m, 6.4m),
    ];

    public LocalizedText ColumnName { get; } = LocalizedText.Of("Gallery.Column.Name");

    public LocalizedText ColumnSku { get; } = LocalizedText.Of("Gallery.Column.Sku");

    public LocalizedText ColumnQuantity { get; } = LocalizedText.Of("Gallery.Column.Quantity");

    public LocalizedText ColumnPrice { get; } = LocalizedText.Of("Gallery.Column.Price");

    public LocalizedText ColumnTotal { get; } = LocalizedText.Of("Gallery.Column.Total");

    // States ----------------------------------------------------------------------------------------------------

    public LocalizedText EmptyTitle { get; } = LocalizedText.Of("Gallery.Empty.Title");

    public LocalizedText EmptyMessage { get; } = LocalizedText.Of("Gallery.Empty.Message");

    public LocalizedText ErrorTitle { get; } = LocalizedText.Of("Gallery.Error.Title");

    public LocalizedText ErrorMessage { get; } = LocalizedText.Of("Gallery.Error.Message");

    public LocalizedText RetryLabel { get; } = LocalizedText.Of("Gallery.Error.Retry");

    public LocalizedText BlockingTitle { get; } = LocalizedText.Of("Gallery.Blocking.Title");

    public LocalizedText BlockingMessage { get; } = LocalizedText.Of("Gallery.Blocking.Message");

    // Badges, alerts, banners, keys -----------------------------------------------------------------------------

    public IReadOnlyList<GalleryBadgeSample> Badges { get; } =
    [
        new(LocalizedText.Of("Gallery.Badge.Neutral"), BadgeTone.Neutral),
        new(LocalizedText.Of("Gallery.Badge.Info"), BadgeTone.Info),
        new(LocalizedText.Of("Gallery.Badge.Success"), BadgeTone.Success),
        new(LocalizedText.Of("Gallery.Badge.Warning"), BadgeTone.Warning),
        new(LocalizedText.Of("Gallery.Badge.Danger"), BadgeTone.Danger),
    ];

    public IReadOnlyList<GalleryAlertSample> Alerts { get; } =
    [
        new(StatusSeverity.Info, LocalizedText.Of("Gallery.Alert.Info.Title"), LocalizedText.Of("Gallery.Alert.Info.Message")),
        new(StatusSeverity.Success, LocalizedText.Of("Gallery.Alert.Success.Title"), LocalizedText.Of("Gallery.Alert.Success.Message")),
        new(StatusSeverity.Warning, LocalizedText.Of("Gallery.Alert.Warning.Title"), LocalizedText.Of("Gallery.Alert.Warning.Message")),
        new(StatusSeverity.Error, LocalizedText.Of("Gallery.Alert.Error.Title"), LocalizedText.Of("Gallery.Alert.Error.Message")),
    ];

    public IReadOnlyList<GalleryBannerSample> Banners { get; } =
    [
        new(LicenseBannerSeverity.Warning, LocalizedText.Of("Gallery.Banner.Warning"), IsDismissible: true),
        new(LicenseBannerSeverity.Grace, LocalizedText.Of("Gallery.Banner.Grace"), IsDismissible: false),
        new(LicenseBannerSeverity.Restricted, LocalizedText.Of("Gallery.Banner.Restricted"), IsDismissible: false),
    ];

    public IReadOnlyList<GalleryKeyHintSample> KeyHints { get; } =
    [
        new("F1", LocalizedText.Of("Gallery.Key.Help")),
        new("Ctrl+Z", LocalizedText.Of("Gallery.Key.Undo")),
        new("Esc", LocalizedText.Of("Gallery.Key.Close")),
        new("Ctrl+Shift+F", LocalizedText.Of("Gallery.Key.Search")),
    ];

    // Dialogs, status messages, language ------------------------------------------------------------------------

    public LocalizedText ConfirmLabel { get; } = LocalizedText.Of("Gallery.Command.Confirm");

    public LocalizedText DestructiveLabel { get; } = LocalizedText.Of("Gallery.Command.Destructive");

    public LocalizedText PromptLabel { get; } = LocalizedText.Of("Gallery.Command.Prompt");

    public LocalizedText CustomLabel { get; } = LocalizedText.Of("Gallery.Command.Custom");

    public LocalizedText LastDialogResult { get; private set; } = LocalizedText.Of("Gallery.Result.None");

    public LocalizedText PostInfoLabel { get; } = LocalizedText.Of("Gallery.Command.PostInfo");

    public LocalizedText PostSuccessLabel { get; } = LocalizedText.Of("Gallery.Command.PostSuccess");

    public LocalizedText PostWarningLabel { get; } = LocalizedText.Of("Gallery.Command.PostWarning");

    public LocalizedText PostErrorLabel { get; } = LocalizedText.Of("Gallery.Command.PostError");

    public LocalizedText PostUndoLabel { get; } = LocalizedText.Of("Gallery.Command.PostUndo");

    public LocalizedText ClearStatusLabel { get; } = LocalizedText.Of("Gallery.Command.ClearStatus");

    public LocalizedText LanguageLabel { get; } = LocalizedText.Of("Gallery.Command.Language");

    [RelayCommand]
    private void ToggleBusy() => IsBusy = !IsBusy;

    [RelayCommand]
    private void ShowState(GalleryDataState state) => DataState = state;

    [RelayCommand]
    private async Task ShowConfirmAsync()
        => await RecordAsync(await _dialogs.ConfirmAsync(new ConfirmRequest(
            LocalizedText.Of("Gallery.Dialog.Confirm.Title"),
            LocalizedText.Of("Gallery.Dialog.Confirm.Message"),
            LocalizedText.Of("Gallery.Dialog.Confirm.Confirm"),
            LocalizedText.Of("Gallery.Dialog.Confirm.Cancel"))));

    [RelayCommand]
    private async Task ShowDestructiveAsync()
        => await RecordAsync(await _dialogs.ConfirmAsync(new ConfirmRequest(
            LocalizedText.Of("Gallery.Dialog.Destructive.Title"),
            LocalizedText.Of("Gallery.Dialog.Destructive.Message"),
            LocalizedText.Of("Gallery.Dialog.Destructive.Confirm"),
            LocalizedText.Of("Gallery.Dialog.Destructive.Cancel"),
            ConfirmKind.Destructive)));

    [RelayCommand]
    private async Task ShowPromptAsync()
    {
        var value = await _dialogs.PromptAsync(new PromptRequest(
            LocalizedText.Of("Gallery.Dialog.Prompt.Title"),
            LocalizedText.Of("Gallery.Dialog.Prompt.Label"),
            LocalizedText.Of("Gallery.Dialog.Prompt.Confirm"),
            LocalizedText.Of("Gallery.Dialog.Prompt.Cancel"),
            MaxLength: 40,
            Validate: text => string.IsNullOrWhiteSpace(text) ? LocalizedText.Of("Gallery.Dialog.Prompt.Required") : null));
        await RecordAsync(value is not null);
    }

    [RelayCommand]
    private async Task ShowCustomAsync()
        => await RecordAsync(await _dialogs.ShowAsync(new GallerySampleDialogViewModel()));

    [RelayCommand]
    private void PostStatus(StatusSeverity severity)
        => _status.Post(new StatusMessage(LocalizedText.Of($"Gallery.Status.{severity}"), severity));

    [RelayCommand]
    private void PostUndo()
        => _status.Post(new StatusMessage(
            LocalizedText.Of("Gallery.Status.Undo"),
            StatusSeverity.Success,
            new StatusAction(LocalizedText.Of("Gallery.Status.Undo.Action"), () => Task.CompletedTask),
            KeyHint: "Ctrl+Z",
            Duration: TimeSpan.FromSeconds(10)));

    [RelayCommand]
    private void ClearStatus() => _status.Dismiss();

    [RelayCommand]
    private Task SetLanguageAsync(string language) => _languages.SwitchAsync(language);

    private Task RecordAsync(bool accepted)
    {
        LastDialogResult = LocalizedText.Of(accepted ? "Gallery.Result.Accepted" : "Gallery.Result.Declined");
        OnPropertyChanged(nameof(LastDialogResult));
        return Task.CompletedTask;
    }
}

/// <summary>A minimal form-size custom dialog for the gallery (shows the base-class chrome: title, busy, Esc).</summary>
public sealed partial class GallerySampleDialogViewModel : DialogViewModel<bool>
{
    public GallerySampleDialogViewModel()
        : base(LocalizedText.Of("Gallery.Dialog.Custom.Title"), DialogSize.Form)
    {
    }

    public LocalizedText Message { get; } = LocalizedText.Of("Gallery.Dialog.Custom.Message");

    public LocalizedText DoneLabel { get; } = LocalizedText.Of("Gallery.Dialog.Custom.Done");

    public LocalizedText CancelLabel { get; } = LocalizedText.Of("Gallery.Dialog.Custom.Cancel");

    [RelayCommand]
    private void Done() => Close(true);

    [RelayCommand]
    private void Dismiss() => Cancel();
}
