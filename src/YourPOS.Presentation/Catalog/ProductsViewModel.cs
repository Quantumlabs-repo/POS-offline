using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Catalog;

/// <summary>
/// The Products page (Operations, <c>products.view</c>): a server-filtered, paged list with search (name, SKU, barcode;
/// Arabic-aware), category, status, low-stock and sort controls, and a list-to-editor flow inside the page: Add or Edit
/// replaces the list with <see cref="ProductEditorViewModel"/> and the breadcrumb shows the product name. Activate or
/// deactivate and stock adjustment act on the selected row. Every action is enforced by the Application layer; the UI only
/// disables what the user cannot do.
/// </summary>
public sealed partial class ProductsViewModel : ObservableObject, INavigationAware, IHasBreadcrumb
{
    private readonly IDispatcher _dispatcher;
    private readonly IDialogService _dialogs;
    private readonly IErrorPresenter _errors;
    private readonly IStatusMessageService _status;
    private readonly ICurrentUser _currentUser;
    private readonly ILocalizationService _localization;
    private readonly IStockAdjustmentLauncher _stock;
    private readonly ILogger<ProductsViewModel> _logger;
    private IReadOnlyList<CategoryDto> _categories = [];
    private CancellationTokenSource? _loadCts;
    private bool _suspendReload;

    public ProductsViewModel(
        IDispatcher dispatcher,
        IDialogService dialogs,
        IErrorPresenter errors,
        IStatusMessageService status,
        ICurrentUser currentUser,
        ILocalizationService localization,
        IStockAdjustmentLauncher stock,
        ILogger<ProductsViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(logger);
        _dispatcher = dispatcher;
        _dialogs = dialogs;
        _errors = errors;
        _status = status;
        _currentUser = currentUser;
        _localization = localization;
        _stock = stock;
        _logger = logger;
        _selectedCategory = CategoryOption.All;
        _selectedStatus = ProductStatusOption.All[0];
        _selectedSort = ProductSortOption.All[0];
        CategoryFilters = [CategoryOption.All];
    }

    public ObservableCollection<ProductRowViewModel> Rows { get; } = [];

    public ObservableCollection<CategoryOption> CategoryFilters { get; }

    public IReadOnlyList<ProductStatusOption> StatusFilters => ProductStatusOption.All;

    public IReadOnlyList<ProductSortOption> SortOptions => ProductSortOption.All;

    public PagerState Pager { get; } = new();

    public bool CanManage => _currentUser.Has(PermissionCodes.ProductsManage);

    public bool CanAdjust => _currentUser.Has(PermissionCodes.InventoryAdjust);

    /// <summary>Cost columns are shown only to users who may see cost (the queries return null for the others).</summary>
    public bool ShowsCost => CostVisibility.CanSeeCost(_currentUser);

    /// <summary>The Task of the most recent load (tests await it; the UI does not).</summary>
    public Task PendingLoad { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowList), nameof(IsEditing))]
    [NotifyPropertyChangedFor(nameof(BreadcrumbDetail))]
    private ProductEditorViewModel? _editor;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private CategoryOption _selectedCategory;

    [ObservableProperty]
    private ProductStatusOption _selectedStatus;

    [ObservableProperty]
    private ProductSortOption _selectedSort;

    [ObservableProperty]
    private bool _sortDescending;

    [ObservableProperty]
    private bool _lowStockOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(HasNoMatches))]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    private LocalizedText? _loadError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(HasNoMatches))]
    private bool _hasLoaded;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(ToggleActiveCommand), nameof(AdjustStockCommand))]
    private ProductRowViewModel? _selected;

    public bool ShowList => Editor is null;

    public bool IsEditing => Editor is not null;

    public bool HasLoadError => LoadError is not null;

    public bool HasFilters => !string.IsNullOrWhiteSpace(SearchText) || SelectedCategory.Id is not null || LowStockOnly
        || SelectedStatus.Value != ProductStatusFilter.Active;

    /// <summary>Loaded, nothing matched, and no filter is set: the catalog is empty.</summary>
    public bool IsEmpty => HasLoaded && !IsLoading && Rows.Count == 0 && !HasFilters;

    /// <summary>Loaded, nothing matched, a filter is set: offer "Clear filters".</summary>
    public bool HasNoMatches => HasLoaded && !IsLoading && Rows.Count == 0 && HasFilters;

    public string? BreadcrumbDetail => Editor is null ? null : Editor.DisplayName ?? _localization["Catalog.Editor.NewTitle"];

    public async Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        await LoadCategoriesAsync(ct).ConfigureAwait(true);
        await LoadAsync(1).ConfigureAwait(true);
    }

    public async Task<bool> OnNavigatingFromAsync(CancellationToken ct)
    {
        if (Editor is not { IsDirty: true })
        {
            return true;
        }

        return await _dialogs.ConfirmAsync(
            new ConfirmRequest(
                LocalizedText.Of("Catalog.Discard.Title"),
                LocalizedText.Of("Catalog.Discard.Message"),
                LocalizedText.Of("Catalog.Discard.Confirm"),
                LocalizedText.Of("Catalog.Discard.Keep"),
                ConfirmKind.Destructive),
            ct).ConfigureAwait(true);
    }

    public void OnNavigatedFrom() => _loadCts?.Cancel();

    [RelayCommand(CanExecute = nameof(CanManage))]
    private async Task AddAsync() => await OpenEditorAsync(null);

    [RelayCommand(CanExecute = nameof(CanActOnSelection))]
    private async Task EditAsync()
    {
        if (Selected is { } row)
        {
            await OpenEditorAsync(row.Id);
        }
    }

    [RelayCommand(CanExecute = nameof(CanToggleSelection))]
    private async Task ToggleActiveAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        if (row.IsActive)
        {
            var confirmed = await _dialogs.ConfirmAsync(new ConfirmRequest(
                LocalizedText.Of("Catalog.Deactivate.Title"),
                LocalizedText.Of("Catalog.Deactivate.Message"),
                LocalizedText.Of("Catalog.Deactivate.Button"),
                LocalizedText.Of("Common.Cancel.Button"),
                ConfirmKind.Destructive));
            if (!confirmed)
            {
                return;
            }
        }

        var result = await _dispatcher.SendAsync(new SetProductActiveCommand(row.Id, !row.IsActive));
        if (result.IsFailure)
        {
            PostError(result.Error, "Catalog.Toggle.Failed");
            return;
        }

        _status.Post(new StatusMessage(LocalizedText.Of(row.IsActive ? "Catalog.Deactivate.Done" : "Catalog.Activate.Done"), StatusSeverity.Success));
        await LoadAsync(Pager.Page);
    }

    [RelayCommand(CanExecute = nameof(CanAdjustSelection))]
    private async Task AdjustStockAsync()
    {
        if (Selected is { } row && await _stock.AdjustAsync(row.Id))
        {
            await LoadAsync(Pager.Page);
        }
    }

    [RelayCommand]
    private async Task RefreshAsync() => await LoadAsync(Pager.Page);

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private async Task PreviousPageAsync() => await LoadAsync(Pager.Page - 1);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextPageAsync() => await LoadAsync(Pager.Page + 1);

    [RelayCommand]
    private void ClearFilters()
    {
        _suspendReload = true;
        try
        {
            SearchText = string.Empty;
            SelectedCategory = CategoryOption.All;
            SelectedStatus = ProductStatusOption.All[0];
            LowStockOnly = false;
        }
        finally
        {
            _suspendReload = false;
        }

        QueueReload();
    }

    private bool CanActOnSelection() => Selected is not null;

    private bool CanToggleSelection() => Selected is not null && CanManage;

    private bool CanAdjustSelection() => Selected is not null && CanAdjust;

    private bool CanGoPrevious() => Pager.CanPrevious;

    private bool CanGoNext() => Pager.CanNext;

    private async Task OpenEditorAsync(Guid? productId)
    {
        ProductDetailsDto? details = null;
        if (productId is { } id)
        {
            var loaded = await _dispatcher.QueryAsync(new GetProductDetailsQuery(id));
            if (loaded.IsFailure)
            {
                PostError(loaded.Error, "Catalog.Editor.LoadFailed");
                return;
            }

            details = loaded.Value;
        }

        await LoadCategoriesAsync(CancellationToken.None);
        Editor = new ProductEditorViewModel(
            details, _categories, _dispatcher, _dialogs, _errors, _status, _currentUser, _stock, _localization.FormattingCulture, OnEditorSavedAsync, CloseEditorAsync);
    }

    private async Task OnEditorSavedAsync(Guid productId)
    {
        Editor = null;
        await LoadAsync(Pager.Page);
        Selected = Rows.FirstOrDefault(row => row.Id == productId);
    }

    private Task CloseEditorAsync()
    {
        Editor = null;
        return Task.CompletedTask;
    }

    private async Task LoadCategoriesAsync(CancellationToken ct)
    {
        var categories = await _dispatcher.QueryAsync(new ListCategoriesQuery(), ct).ConfigureAwait(true);
        if (categories.IsFailure)
        {
            return;
        }

        _categories = categories.Value;
        var selectedId = SelectedCategory.Id;
        CategoryFilters.Clear();
        CategoryFilters.Add(CategoryOption.All);
        foreach (var category in categories.Value)
        {
            CategoryFilters.Add(CategoryOption.From(category));
        }

        _suspendReload = true;
        try
        {
            SelectedCategory = CategoryFilters.FirstOrDefault(option => option.Id is not null && option.Id == selectedId) ?? CategoryOption.All;
        }
        finally
        {
            _suspendReload = false;
        }
    }

    private void QueueReload()
    {
        if (_suspendReload)
        {
            return;
        }

        PendingLoad = LoadAsync(1);
    }

    private async Task LoadAsync(int page)
    {
        _loadCts?.Cancel();
        using var cts = new CancellationTokenSource();
        _loadCts = cts;
        var ct = cts.Token;
        IsLoading = true;
        LoadError = null;
        try
        {
            var query = new ListProductsQuery(
                string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
                SelectedCategory.Id,
                SelectedStatus.Value,
                LowStockOnly,
                SelectedSort.Value,
                SortDescending ? SortDirection.Descending : SortDirection.Ascending,
                Math.Max(1, page),
                Pager.PageSize);
            var result = await _dispatcher.QueryAsync(query, ct).ConfigureAwait(true);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (result.IsFailure)
            {
                LoadError = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Catalog.Load.Failed");
                return;
            }

            var selectedId = Selected?.Id;
            var culture = _localization.FormattingCulture;
            Rows.Clear();
            foreach (var item in result.Value.Items)
            {
                Rows.Add(new ProductRowViewModel(item, culture));
            }

            Pager.Update(result.Value);
            HasLoaded = true;
            Selected = Rows.FirstOrDefault(row => row.Id == selectedId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLoadFailed(exception);
            LoadError = LocalizedText.Of("Catalog.Load.Failed");
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(HasNoMatches));
            PreviousPageCommand.NotifyCanExecuteChanged();
            NextPageCommand.NotifyCanExecuteChanged();
            if (ReferenceEquals(_loadCts, cts))
            {
                _loadCts = null;
            }
        }
    }

    private void PostError(Error error, string fallbackKey)
        => _status.Post(new StatusMessage(_errors.Present(error).Inline ?? LocalizedText.Of(fallbackKey), StatusSeverity.Error));

    partial void OnSearchTextChanged(string value) => QueueReload();

    partial void OnSelectedCategoryChanged(CategoryOption value) => QueueReload();

    partial void OnSelectedStatusChanged(ProductStatusOption value) => QueueReload();

    partial void OnSelectedSortChanged(ProductSortOption value) => QueueReload();

    partial void OnSortDescendingChanged(bool value) => QueueReload();

    partial void OnLowStockOnlyChanged(bool value) => QueueReload();

    [LoggerMessage(Level = LogLevel.Error, Message = "The product list could not be loaded.")]
    private partial void LogLoadFailed(Exception exception);
}
