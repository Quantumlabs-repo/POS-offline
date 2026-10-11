using YourPOS.Application.Catalog;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Inventory;

/// <summary>
/// Opens the stock adjustment form for a product from any page (Products, Inventory): loads the product's current stock and
/// cost, shows <see cref="StockAdjustDialogViewModel"/> and reports the outcome in the status bar. True = stock was posted.
/// </summary>
public interface IStockAdjustmentLauncher
{
    Task<bool> AdjustAsync(Guid productId, StockAdjustmentKind? preset = null, CancellationToken ct = default);
}

/// <inheritdoc />
public sealed class StockAdjustmentLauncher(
    IDispatcher dispatcher,
    IDialogService dialogs,
    IErrorPresenter errors,
    IStatusMessageService status,
    ILocalizationService localization) : IStockAdjustmentLauncher
{
    public async Task<bool> AdjustAsync(Guid productId, StockAdjustmentKind? preset = null, CancellationToken ct = default)
    {
        var details = await dispatcher.QueryAsync(new GetProductDetailsQuery(productId), ct).ConfigureAwait(true);
        if (details.IsFailure)
        {
            status.Post(new StatusMessage(
                errors.Present(details.Error).Inline ?? LocalizedText.Of("Stock.Adjust.LoadFailed"), StatusSeverity.Error));
            return false;
        }

        var product = details.Value;
        var target = new StockAdjustTarget(
            product.ProductId, product.Name, product.SaleUnit, product.QuantityOnHand, product.AverageCost, product.HasStockMovements);
        var posted = await dialogs.ShowAsync(new StockAdjustDialogViewModel(target, preset, dispatcher, errors, localization.FormattingCulture), ct).ConfigureAwait(true);
        if (posted)
        {
            status.Post(new StatusMessage(LocalizedText.Of("Stock.Adjust.Done"), StatusSeverity.Success));
        }

        return posted;
    }
}
