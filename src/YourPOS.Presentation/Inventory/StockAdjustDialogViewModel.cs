using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Inventory;

/// <summary>The product a stock adjustment is for (what the dialog needs to show and to offer).</summary>
public sealed record StockAdjustTarget(
    Guid ProductId,
    string Name,
    SaleUnit SaleUnit,
    decimal QuantityOnHand,
    decimal? AverageCost,
    bool HasStockMovements);

/// <summary>An entry of the "what happened" choice (label = <c>Enum.StockAdjustmentKind.*</c>).</summary>
public sealed record StockKindOption(StockAdjustmentKind Kind, LocalizedText Label);

/// <summary>
/// The stock adjustment form (ROADMAP Phase 5; DESIGN-SYSTEM §9.10): add stock, remove stock, damage or loss, a counted
/// quantity, and the one-time opening stock (which needs the unit cost and starts the average). Posts
/// <see cref="AdjustStockCommand"/>; every change becomes a traceable stock movement in the Application layer. Negative
/// results, missing reasons and the opening-stock rule are enforced there too; this form only guides. Result true = posted.
/// </summary>
public sealed partial class StockAdjustDialogViewModel : DialogViewModel<bool>
{
    private readonly IDispatcher _dispatcher;
    private readonly IErrorPresenter _errors;
    private readonly StockAdjustTarget _target;
    private readonly IFormatProvider _culture;

    public StockAdjustDialogViewModel(
        StockAdjustTarget target,
        StockAdjustmentKind? preset,
        IDispatcher dispatcher,
        IErrorPresenter errors,
        IFormatProvider culture)
        : base(LocalizedText.Of("Stock.Adjust.Title"), DialogSize.Form)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(culture);
        _culture = culture;
        _target = target;
        _dispatcher = dispatcher;
        _errors = errors;
        Kinds =
        [
            .. new[]
                {
                    StockAdjustmentKind.InitialStock,
                    StockAdjustmentKind.Increase,
                    StockAdjustmentKind.Decrease,
                    StockAdjustmentKind.Damage,
                    StockAdjustmentKind.CountedQuantity,
                }
                .Where(kind => kind != StockAdjustmentKind.InitialStock || !target.HasStockMovements)
                .Select(kind => new StockKindOption(kind, LocalizedText.ForEnum(kind))),
        ];
        _selectedKind = Kinds.FirstOrDefault(option => option.Kind == preset)
            ?? Kinds.First(option => option.Kind == (target.HasStockMovements ? StockAdjustmentKind.Increase : StockAdjustmentKind.InitialStock));
    }

    public string ProductName => _target.Name;

    public int QuantityDecimals => StockQuantity.Decimals(_target.SaleUnit);

    public decimal QuantityOnHand => _target.QuantityOnHand;

    public string QuantityOnHandText => StockQuantity.Display(_target.QuantityOnHand, _culture);

    /// <summary>The stock after this change as text (empty until a quantity is entered).</summary>
    public string NewQuantityText => NewQuantity is { } value ? StockQuantity.Display(value, _culture) : string.Empty;

    /// <summary>Null when the user may not see cost.</summary>
    public decimal? AverageCost => _target.AverageCost;

    public IReadOnlyList<StockKindOption> Kinds { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RequiresUnitCost), nameof(ShowsAverageCost), nameof(RequiresReason), nameof(QuantityLabel), nameof(NewQuantity), nameof(NewQuantityIsNegative))]
    private StockKindOption _selectedKind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewQuantity), nameof(NewQuantityText), nameof(NewQuantityIsNegative))]
    private decimal? _quantity;

    [ObservableProperty]
    private decimal? _unitCost;

    [ObservableProperty]
    private string _reason = string.Empty;

    [ObservableProperty]
    private LocalizedText? _quantityError;

    [ObservableProperty]
    private LocalizedText? _unitCostError;

    [ObservableProperty]
    private LocalizedText? _reasonError;

    [ObservableProperty]
    private LocalizedText? _error;

    /// <summary>Opening stock only: the unit cost is required and starts the average cost.</summary>
    public bool RequiresUnitCost => SelectedKind.Kind == StockAdjustmentKind.InitialStock;

    /// <summary>"Valued at the current average cost" is shown for added stock when cost is visible (it does not change the average).</summary>
    public bool ShowsAverageCost => SelectedKind.Kind == StockAdjustmentKind.Increase && AverageCost is not null;

    public bool RequiresReason => SelectedKind.Kind != StockAdjustmentKind.InitialStock;

    public LocalizedText QuantityLabel => LocalizedText.Of(SelectedKind.Kind switch
    {
        StockAdjustmentKind.CountedQuantity => "Stock.Adjust.CountedQuantity.Label",
        StockAdjustmentKind.InitialStock => "Stock.Adjust.OpeningQuantity.Label",
        _ => "Stock.Adjust.Quantity.Label",
    });

    /// <summary>The stock on hand after this change; null until a quantity is entered.</summary>
    public decimal? NewQuantity => Quantity is not { } entered
        ? null
        : SelectedKind.Kind switch
        {
            StockAdjustmentKind.InitialStock => _target.QuantityOnHand + entered,
            StockAdjustmentKind.Increase => _target.QuantityOnHand + entered,
            StockAdjustmentKind.Decrease or StockAdjustmentKind.Damage => _target.QuantityOnHand - entered,
            _ => entered,
        };

    public bool NewQuantityIsNegative => NewQuantity < 0m;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        ClearErrors();
        var kind = SelectedKind.Kind;
        QuantityError = Quantity is null ? LocalizedText.Of("Error.Validation.Required") : null;
        UnitCostError = kind == StockAdjustmentKind.InitialStock && UnitCost is null ? LocalizedText.Of("Error.Inventory.UnitCostRequired") : null;
        var reason = Reason.Trim();
        ReasonError = RequiresReason && reason.Length == 0 ? LocalizedText.Of("Error.Inventory.ReasonRequired") : null;
        if (QuantityError is not null || UnitCostError is not null || ReasonError is not null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _dispatcher.SendAsync(new AdjustStockCommand(
                _target.ProductId,
                kind,
                Quantity!.Value,
                kind == StockAdjustmentKind.InitialStock ? UnitCost : null,
                kind == StockAdjustmentKind.InitialStock ? null : reason));
            if (result.IsFailure)
            {
                ApplyFailure(result.Error);
                return;
            }

            Close(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Dismiss() => Cancel();

    private void ApplyFailure(Error error)
    {
        var presented = _errors.Present(error);
        QuantityError = presented.First(nameof(AdjustStockCommand.Quantity));
        UnitCostError = presented.First(nameof(AdjustStockCommand.UnitCost));
        ReasonError = presented.First(nameof(AdjustStockCommand.Reason));
        Error = QuantityError is null && UnitCostError is null && ReasonError is null
            ? presented.Inline ?? LocalizedText.Of("Stock.Adjust.Failed")
            : null;
    }

    private void ClearErrors()
    {
        QuantityError = null;
        UnitCostError = null;
        ReasonError = null;
        Error = null;
    }

    partial void OnSelectedKindChanged(StockKindOption value) => ClearErrors();
}
