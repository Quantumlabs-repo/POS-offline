using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Inventory;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Catalog;

/// <summary>
/// "Correct average cost" (U14, DESIGN-SYSTEM §9.10): the only manual path to a product's average cost. Owner only
/// (<c>inventory.cost.correct</c>), confirmed with the Owner's own password inside this form (step-up). It shows the current
/// average (4 decimals) and the quantity on hand, takes the new average and a reason of 3 to 200 characters, and states that
/// past sales, profit and stock history are not changed. Result true = corrected.
/// </summary>
public sealed partial class CorrectAverageCostDialogViewModel : StepUpDialogBase
{
    private readonly IDispatcher _dispatcher;
    private readonly Guid _productId;

    public CorrectAverageCostDialogViewModel(
        Guid productId,
        string productName,
        decimal currentAverageCost,
        decimal quantityOnHand,
        IFormatProvider culture,
        IDispatcher dispatcher,
        IErrorPresenter errors,
        ICurrentUser currentUser)
        : base(LocalizedText.Of("CorrectCost.Title"), DialogSize.Form, dispatcher, errors, currentUser)
    {
        ArgumentNullException.ThrowIfNull(productName);
        ArgumentNullException.ThrowIfNull(culture);
        _dispatcher = dispatcher;
        _productId = productId;
        ProductName = productName;
        CurrentAverageCost = currentAverageCost;
        QuantityOnHand = quantityOnHand;
        QuantityOnHandText = StockQuantity.Display(quantityOnHand, culture);
    }

    public string ProductName { get; }

    public decimal CurrentAverageCost { get; }

    public decimal QuantityOnHand { get; }

    public string QuantityOnHandText { get; }

    [ObservableProperty]
    private decimal? _newAverageCost;

    [ObservableProperty]
    private string _reason = string.Empty;

    [ObservableProperty]
    private LocalizedText? _newAverageCostError;

    [ObservableProperty]
    private LocalizedText? _reasonError;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        NewAverageCostError = null;
        ReasonError = null;
        var reason = Reason.Trim();
        if (NewAverageCost is null)
        {
            NewAverageCostError = LocalizedText.Of("Error.Validation.Required");
        }
        else if (Math.Round(NewAverageCost.Value, 4, MidpointRounding.AwayFromZero) == Math.Round(CurrentAverageCost, 4, MidpointRounding.AwayFromZero))
        {
            NewAverageCostError = LocalizedText.Of("CorrectCost.Unchanged");
        }

        if (reason.Length is < 3 or > 200)
        {
            ReasonError = LocalizedText.Of("CorrectCost.Reason.Invalid");
        }

        if (NewAverageCostError is not null || ReasonError is not null)
        {
            return;
        }

        var cost = NewAverageCost!.Value;
        await RunWithStepUpAsync(
            PermissionCodes.InventoryCostCorrect,
            nameof(CorrectAverageCostCommand),
            async grant => await _dispatcher.SendAsync(new CorrectAverageCostCommand(_productId, cost, reason, grant)));
    }

    [RelayCommand]
    private void Dismiss() => Cancel();

    protected override void ApplyFailure(Error error)
    {
        var presented = Errors.Present(error);
        NewAverageCostError = presented.First(nameof(CorrectAverageCostCommand.NewAverageCost));
        ReasonError = presented.First(nameof(CorrectAverageCostCommand.Reason));
        if (error.Code == InventoryErrors.CostUnchanged)
        {
            NewAverageCostError = presented.Inline;
            Error = null;
            return;
        }

        Error = NewAverageCostError is null && ReasonError is null
            ? presented.Inline ?? LocalizedText.Of("StepUp.Failed")
            : null;
    }
}
