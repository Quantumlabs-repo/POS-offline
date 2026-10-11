using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Domain.Catalog;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Catalog;

/// <summary>
/// The product form (DESIGN-SYSTEM §7.7; list page to edit page in the shell): name, SKU, category, sale unit, price, tax
/// rate, minimum stock and barcodes. The average cost and the stock on hand are shown read-only (U7): the only manual path
/// to the average cost is the Owner-only "Correct average cost" action, and stock changes go through the stock adjustment
/// form. For an existing product the barcodes are added and removed immediately (each is its own audited command); for a new
/// product they are sent with the create command.
/// </summary>
public sealed partial class ProductEditorViewModel : ObservableObject
{
    private readonly IDispatcher _dispatcher;
    private readonly IDialogService _dialogs;
    private readonly IErrorPresenter _errors;
    private readonly IStatusMessageService _status;
    private readonly ICurrentUser _currentUser;
    private readonly IStockAdjustmentLauncher _stock;
    private readonly IFormatProvider _culture;
    private readonly Func<Guid, Task> _onSaved;
    private readonly Func<Task> _onClosed;
    private ProductDetailsDto? _existing;
    private string _snapshot = string.Empty;

    public ProductEditorViewModel(
        ProductDetailsDto? existing,
        IReadOnlyList<CategoryDto> categories,
        IDispatcher dispatcher,
        IDialogService dialogs,
        IErrorPresenter errors,
        IStatusMessageService status,
        ICurrentUser currentUser,
        IStockAdjustmentLauncher stock,
        IFormatProvider culture,
        Func<Guid, Task> onSaved,
        Func<Task> onClosed)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(onSaved);
        ArgumentNullException.ThrowIfNull(onClosed);
        _dispatcher = dispatcher;
        _dialogs = dialogs;
        _errors = errors;
        _status = status;
        _currentUser = currentUser;
        _stock = stock;
        _culture = culture;
        _onSaved = onSaved;
        _onClosed = onClosed;
        _existing = existing;

        // A deactivated category stays pickable only while the product already belongs to it.
        Categories =
        [
            CategoryOption.None,
            .. categories.Where(category => category.IsActive || category.CategoryId == existing?.CategoryId).Select(CategoryOption.From),
        ];
        CanManage = currentUser.Has(PermissionCodes.ProductsManage);
        ShowsCost = CostVisibility.CanSeeCost(currentUser);
        Load(existing);
    }

    public IReadOnlyList<CategoryOption> Categories { get; }

    public IReadOnlyList<SaleUnitOption> Units => SaleUnitOption.All;

    public ObservableCollection<string> Barcodes { get; } = [];

    public bool CanManage { get; }

    public bool ShowsCost { get; }

    public bool IsEdit => _existing is not null;

    public bool IsCreate => _existing is null;

    public Guid? ProductId => _existing?.ProductId;

    /// <summary>The page title and breadcrumb tail: the product name, or null for a new product.</summary>
    public string? DisplayName => _existing?.Name;

    public LocalizedText Heading => LocalizedText.Of(IsEdit ? "Catalog.Editor.EditTitle" : "Catalog.Editor.NewTitle");

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _sku = string.Empty;

    [ObservableProperty]
    private CategoryOption _selectedCategory = CategoryOption.None;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantityDecimals), nameof(StockQuantityOnHand))]
    private SaleUnitOption _selectedUnit = SaleUnitOption.For(SaleUnit.Each);

    [ObservableProperty]
    private decimal? _salePrice;

    [ObservableProperty]
    private decimal? _taxRatePercent;

    [ObservableProperty]
    private decimal? _minStock;

    [ObservableProperty]
    private string _newBarcode = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private LocalizedText? _nameError;

    [ObservableProperty]
    private LocalizedText? _skuError;

    [ObservableProperty]
    private LocalizedText? _categoryError;

    [ObservableProperty]
    private LocalizedText? _priceError;

    [ObservableProperty]
    private LocalizedText? _taxError;

    [ObservableProperty]
    private LocalizedText? _minStockError;

    [ObservableProperty]
    private LocalizedText? _barcodeError;

    [ObservableProperty]
    private LocalizedText? _error;

    /// <summary>The read-only average cost with full precision (4 decimals); null when the user may not see cost or the product is new.</summary>
    public decimal? AverageCost => ShowsCost ? _existing?.AverageCost : null;

    public decimal StockQuantityOnHand => _existing?.QuantityOnHand ?? 0m;

    /// <summary>The tax rate is a percentage with up to two decimals.</summary>
    public int TaxDecimals => 2;

    public int QuantityDecimals => StockQuantity.Decimals(SelectedUnit.Value);

    public bool HasStockMovements => _existing?.HasStockMovements ?? false;

    /// <summary>An existing product with no stock history yet: the page offers "Enter opening stock".</summary>
    public bool CanEnterOpeningStock => IsEdit && !HasStockMovements && _currentUser.Has(PermissionCodes.InventoryAdjust);

    public bool CanAdjustStock => IsEdit && _currentUser.Has(PermissionCodes.InventoryAdjust);

    /// <summary>Owner only (<c>inventory.cost.correct</c>); other users see the action disabled with the reason.</summary>
    public bool CanCorrectCost => IsEdit && ShowsCost && _currentUser.Has(PermissionCodes.InventoryCostCorrect);

    public bool ShowsCorrectCost => IsEdit && ShowsCost;

    public LocalizedText CorrectCostHint => LocalizedText.Of(CanCorrectCost ? "Catalog.Editor.CostHelper" : "Catalog.Editor.CostOwnerOnly");

    public bool IsDirty => Snapshot() != _snapshot;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        ClearErrors();
        var name = Name.Trim();
        NameError = name.Length == 0 ? LocalizedText.Of("Error.Catalog.InvalidName") : null;
        PriceError = SalePrice is null ? LocalizedText.Of("Error.Catalog.InvalidPrice") : null;
        TaxError = IsEdit && TaxRatePercent is null ? LocalizedText.Of("Error.Catalog.InvalidTaxRate") : null;
        if (NameError is not null || PriceError is not null || TaxError is not null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var sku = string.IsNullOrWhiteSpace(Sku) ? null : Sku.Trim();
            var result = _existing is null
                ? await CreateAsync(name, sku)
                : await UpdateAsync(_existing, name, sku);
            if (result is { } savedId)
            {
                _status.Post(new StatusMessage(LocalizedText.Of(IsEdit ? "Catalog.Editor.Saved" : "Catalog.Editor.Created"), StatusSeverity.Success));
                await _onSaved(savedId);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanSave() => CanManage && !IsBusy;

    private async Task<Guid?> CreateAsync(string name, string? sku)
    {
        var created = await _dispatcher.SendAsync(new CreateProductCommand(
            name, sku, SelectedCategory.Id, SelectedUnit.Value, SalePrice!.Value, TaxRatePercent, MinStock, [.. Barcodes]));
        if (created.IsFailure)
        {
            ApplyFailure(created.Error);
            return null;
        }

        return created.Value;
    }

    private async Task<Guid?> UpdateAsync(ProductDetailsDto existing, string name, string? sku)
    {
        var updated = await _dispatcher.SendAsync(new UpdateProductCommand(
            existing.ProductId, name, sku, SelectedCategory.Id, SelectedUnit.Value, TaxRatePercent!.Value, MinStock));
        if (updated.IsFailure)
        {
            ApplyFailure(updated.Error);
            return null;
        }

        if (SalePrice!.Value != existing.SalePrice)
        {
            var priced = await _dispatcher.SendAsync(new ChangeProductPriceCommand(existing.ProductId, SalePrice.Value));
            if (priced.IsFailure)
            {
                // The descriptive fields are saved; keep the form open on the price problem with fresh details.
                await ReloadAsync(existing.ProductId);
                ApplyFailure(priced.Error);
                return null;
            }
        }

        return existing.ProductId;
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (IsDirty)
        {
            var discard = await _dialogs.ConfirmAsync(new ConfirmRequest(
                LocalizedText.Of("Catalog.Discard.Title"),
                LocalizedText.Of("Catalog.Discard.Message"),
                LocalizedText.Of("Catalog.Discard.Confirm"),
                LocalizedText.Of("Catalog.Discard.Keep"),
                ConfirmKind.Destructive));
            if (!discard)
            {
                return;
            }
        }

        await _onClosed();
    }

    [RelayCommand]
    private async Task AddBarcodeAsync()
    {
        BarcodeError = null;
        var code = NewBarcode.Trim();
        if (code.Length == 0)
        {
            return;
        }

        if (Barcodes.Contains(code, StringComparer.Ordinal))
        {
            BarcodeError = LocalizedText.Of("Error.Catalog.DuplicateBarcode");
            return;
        }

        if (_existing is null)
        {
            Barcodes.Add(code);
            NewBarcode = string.Empty;
            return;
        }

        var result = await _dispatcher.SendAsync(new AddBarcodeCommand(_existing.ProductId, code));
        if (result.IsFailure)
        {
            BarcodeError = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Catalog.Barcode.Failed");
            return;
        }

        Barcodes.Add(code);
        NewBarcode = string.Empty;
        await RefreshSnapshotAfterBarcodeChangeAsync();
    }

    [RelayCommand]
    private async Task RemoveBarcodeAsync(string? code)
    {
        BarcodeError = null;
        if (string.IsNullOrEmpty(code) || !Barcodes.Contains(code))
        {
            return;
        }

        if (_existing is not null)
        {
            var result = await _dispatcher.SendAsync(new RemoveBarcodeCommand(_existing.ProductId, code));
            if (result.IsFailure)
            {
                BarcodeError = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Catalog.Barcode.Failed");
                return;
            }
        }

        Barcodes.Remove(code);
        await RefreshSnapshotAfterBarcodeChangeAsync();
    }

    [RelayCommand(CanExecute = nameof(CanEnterOpeningStock))]
    private async Task EnterOpeningStockAsync() => await AdjustAsync(StockAdjustmentKind.InitialStock);

    [RelayCommand(CanExecute = nameof(CanAdjustStock))]
    private async Task AdjustStockAsync() => await AdjustAsync(null);

    [RelayCommand(CanExecute = nameof(CanCorrectCost))]
    private async Task CorrectAverageCostAsync()
    {
        if (_existing is not { AverageCost: { } current } existing)
        {
            return;
        }

        var dialog = new CorrectAverageCostDialogViewModel(
            existing.ProductId, existing.Name, current, existing.QuantityOnHand, _culture,
            _dispatcher, _errors, _currentUser);
        if (await _dialogs.ShowAsync(dialog))
        {
            _status.Post(new StatusMessage(LocalizedText.Of("CorrectCost.Done"), StatusSeverity.Success));
            await ReloadAsync(existing.ProductId, keepEdits: IsDirty);
        }
    }

    private async Task AdjustAsync(StockAdjustmentKind? preset)
    {
        if (_existing is not { } existing)
        {
            return;
        }

        if (await _stock.AdjustAsync(existing.ProductId, preset))
        {
            await ReloadAsync(existing.ProductId, keepEdits: IsDirty);
        }
    }

    /// <summary>
    /// Re-reads the product (stock, average cost, barcodes) and resets the form to it. With <paramref name="keepEdits"/> only
    /// the read-only facts are refreshed, so unsaved edits survive a stock action.
    /// </summary>
    private async Task ReloadAsync(Guid productId, bool keepEdits = false)
    {
        var details = await _dispatcher.QueryAsync(new GetProductDetailsQuery(productId));
        if (details.IsFailure)
        {
            Error = _errors.Present(details.Error).Inline ?? LocalizedText.Of("Catalog.Editor.LoadFailed");
            return;
        }

        _existing = details.Value;
        if (!keepEdits)
        {
            Load(details.Value);
        }

        NotifyReadOnlyFacts();
    }

    private Task RefreshSnapshotAfterBarcodeChangeAsync()
    {
        // Barcode changes are saved immediately: they are not unsaved work, so the snapshot follows them.
        _snapshot = Snapshot();
        return Task.CompletedTask;
    }

    private void Load(ProductDetailsDto? product)
    {
        Name = product?.Name ?? string.Empty;
        Sku = product?.Sku ?? string.Empty;
        SelectedCategory = Categories.FirstOrDefault(option => option.Id == product?.CategoryId) ?? CategoryOption.None;
        SelectedUnit = SaleUnitOption.For(product?.SaleUnit ?? SaleUnit.Each);
        SalePrice = product?.SalePrice;
        TaxRatePercent = product?.TaxRatePercent;
        MinStock = product?.MinStock;
        NewBarcode = string.Empty;
        Barcodes.Clear();
        foreach (var code in product?.Barcodes ?? [])
        {
            Barcodes.Add(code);
        }

        _snapshot = Snapshot();
    }

    private void NotifyReadOnlyFacts()
    {
        OnPropertyChanged(nameof(AverageCost));
        OnPropertyChanged(nameof(StockQuantityOnHand));
        OnPropertyChanged(nameof(HasStockMovements));
        OnPropertyChanged(nameof(CanEnterOpeningStock));
        OnPropertyChanged(nameof(DisplayName));
        EnterOpeningStockCommand.NotifyCanExecuteChanged();
        AdjustStockCommand.NotifyCanExecuteChanged();
        CorrectAverageCostCommand.NotifyCanExecuteChanged();
    }

    private string Snapshot()
        => string.Join(
            '\u001f',
            Name.Trim(),
            Sku.Trim(),
            SelectedCategory.Id,
            SelectedUnit.Value,
            SalePrice,
            TaxRatePercent,
            MinStock,
            string.Join(',', Barcodes));

    private void ApplyFailure(Error error)
    {
        var presented = _errors.Present(error);
        NameError = presented.First(nameof(CreateProductCommand.Name));
        SkuError = presented.First(nameof(CreateProductCommand.Sku)) ?? CodeText(error, CatalogErrors.DuplicateSku, CatalogErrors.InvalidSku);
        CategoryError = presented.First(nameof(CreateProductCommand.CategoryId))
            ?? CodeText(error, CatalogErrors.CategoryNotFound, CatalogErrors.CategoryInactive);
        PriceError = presented.First(nameof(CreateProductCommand.SalePrice)) ?? CodeText(error, CatalogErrors.InvalidPrice);
        TaxError = presented.First(nameof(CreateProductCommand.TaxRatePercent)) ?? CodeText(error, CatalogErrors.InvalidTaxRate);
        MinStockError = presented.First(nameof(CreateProductCommand.MinStock)) ?? CodeText(error, CatalogErrors.InvalidMinStock);
        BarcodeError = presented.First(nameof(CreateProductCommand.Barcodes))
            ?? presented.FirstUnder(nameof(CreateProductCommand.Barcodes))
            ?? CodeText(error, CatalogErrors.DuplicateBarcode, CatalogErrors.InvalidBarcode, CatalogErrors.TooManyBarcodes);
        var anyField = NameError ?? SkuError ?? CategoryError ?? PriceError ?? TaxError ?? MinStockError ?? BarcodeError;
        Error = anyField is null ? presented.Inline ?? LocalizedText.Of("Catalog.Editor.SaveFailed") : null;
    }

    private static LocalizedText? CodeText(Error error, params string[] codes)
        => codes.Contains(error.Code, StringComparer.Ordinal) ? LocalizedText.Of("Error." + error.Code) : null;

    private void ClearErrors()
    {
        NameError = null;
        SkuError = null;
        CategoryError = null;
        PriceError = null;
        TaxError = null;
        MinStockError = null;
        BarcodeError = null;
        Error = null;
    }

    partial void OnIsBusyChanged(bool value) => SaveCommand.NotifyCanExecuteChanged();
}
