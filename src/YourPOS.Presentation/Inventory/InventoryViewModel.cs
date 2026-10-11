using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Inventory;

/// <summary>Which of the two inventory views is showing.</summary>
public enum InventoryTab
{
    Levels,
    Movements,
}

/// <summary>
/// The Inventory page (Operations, <c>inventory.view</c>): the stock levels (what is on hand, what is low or negative) and
/// the stock movement ledger (every change with its type, quantity, reason and user). The selected product can be adjusted
/// (add, remove, damage or loss, count, or the one-time opening stock) and its history opened. Cost and stock value appear
/// only for users who may see cost. Quantities are never edited here; every change is a traceable movement.
/// </summary>
public sealed partial class InventoryViewModel : ObservableObject, INavigationAware
{
    private readonly IDispatcher _dispatcher;
    private readonly IErrorPresenter _errors;
    private readonly IStatusMessageService _status;
    private readonly ICurrentUser _currentUser;
    private readonly ILocalizationService _localization;
    private readonly IStockAdjustmentLauncher _stock;
    private readonly TimeProvider _time;
    private readonly ILogger<InventoryViewModel> _logger;
    private CancellationTokenSource? _levelsCts;
    private CancellationTokenSource? _movementsCts;
    private bool _suspendReload;

    public InventoryViewModel(
        IDispatcher dispatcher,
        IErrorPresenter errors,
        IStatusMessageService status,
        ICurrentUser currentUser,
        ILocalizationService localization,
        IStockAdjustmentLauncher stock,
        TimeProvider time,
        ILogger<InventoryViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _dispatcher = dispatcher;
        _errors = errors;
        _status = status;
        _currentUser = currentUser;
        _localization = localization;
        _stock = stock;
        _time = time;
        _logger = logger;
        _selectedCategory = CategoryOption.All;
        _selectedType = MovementTypeOption.All[0];
        CategoryFilters = [CategoryOption.All];
    }

    public ObservableCollection<StockLevelRowViewModel> Levels { get; } = [];

    public ObservableCollection<StockMovementRowViewModel> Movements { get; } = [];

    public ObservableCollection<CategoryOption> CategoryFilters { get; }

    public IReadOnlyList<MovementTypeOption> TypeFilters => MovementTypeOption.All;

    public PagerState LevelsPager { get; } = new();

    public PagerState MovementsPager { get; } = new();

    public bool CanAdjust => _currentUser.Has(PermissionCodes.InventoryAdjust);

    public bool ShowsCost => CostVisibility.CanSeeCost(_currentUser);

    /// <summary>The Task of the most recent load (tests await it; the UI does not).</summary>
    public Task PendingLoad { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLevelsTab), nameof(IsMovementsTab))]
    private InventoryTab _tab = InventoryTab.Levels;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private CategoryOption _selectedCategory;

    [ObservableProperty]
    private bool _includeInactive;

    [ObservableProperty]
    private bool _lowStockOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProductFilter))]
    private Guid? _movementProductId;

    [ObservableProperty]
    private string _movementProductName = string.Empty;

    [ObservableProperty]
    private MovementTypeOption _selectedType;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLevelsEmpty), nameof(LevelsHaveNoMatches), nameof(IsMovementsEmpty))]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    private LocalizedText? _loadError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLevelsEmpty), nameof(LevelsHaveNoMatches))]
    private bool _levelsLoaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMovementsEmpty))]
    private bool _movementsLoaded;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AdjustStockCommand), nameof(ShowHistoryCommand))]
    private StockLevelRowViewModel? _selectedLevel;

    /// <summary>Two-way for the tab radio buttons: choosing the tab loads it.</summary>
    public bool IsLevelsTab
    {
        get => Tab == InventoryTab.Levels;
        set
        {
            if (value && Tab != InventoryTab.Levels)
            {
                Tab = InventoryTab.Levels;
                PendingLoad = LoadLevelsAsync(LevelsPager.Page);
            }
        }
    }

    /// <summary>Two-way for the tab radio buttons: choosing the tab loads it.</summary>
    public bool IsMovementsTab
    {
        get => Tab == InventoryTab.Movements;
        set
        {
            if (value && Tab != InventoryTab.Movements)
            {
                Tab = InventoryTab.Movements;
                PendingLoad = LoadMovementsAsync(1);
            }
        }
    }

    public bool HasLoadError => LoadError is not null;

    public bool HasProductFilter => MovementProductId is not null;

    public bool HasLevelFilters => !string.IsNullOrWhiteSpace(SearchText) || SelectedCategory.Id is not null || IncludeInactive || LowStockOnly;

    public bool IsLevelsEmpty => LevelsLoaded && !IsLoading && Levels.Count == 0 && !HasLevelFilters;

    public bool LevelsHaveNoMatches => LevelsLoaded && !IsLoading && Levels.Count == 0 && HasLevelFilters;

    public bool IsMovementsEmpty => MovementsLoaded && !IsLoading && Movements.Count == 0;

    public async Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        var categories = await _dispatcher.QueryAsync(new ListCategoriesQuery(), ct).ConfigureAwait(true);
        if (categories.IsSuccess)
        {
            foreach (var category in categories.Value)
            {
                CategoryFilters.Add(CategoryOption.From(category));
            }
        }

        await LoadLevelsAsync(1).ConfigureAwait(true);
    }

    public void OnNavigatedFrom()
    {
        _levelsCts?.Cancel();
        _movementsCts?.Cancel();
    }

    [RelayCommand]
    private async Task ShowLevelsAsync()
    {
        Tab = InventoryTab.Levels;
        await LoadLevelsAsync(LevelsPager.Page);
    }

    [RelayCommand]
    private async Task ShowMovementsAsync()
    {
        Tab = InventoryTab.Movements;
        await LoadMovementsAsync(1);
    }

    [RelayCommand(CanExecute = nameof(CanAdjustSelected))]
    private async Task AdjustStockAsync()
    {
        if (SelectedLevel is { } row && await _stock.AdjustAsync(row.ProductId))
        {
            await LoadLevelsAsync(LevelsPager.Page);
        }
    }

    [RelayCommand(CanExecute = nameof(CanShowHistory))]
    private async Task ShowHistoryAsync()
    {
        if (SelectedLevel is not { } row)
        {
            return;
        }

        _suspendReload = true;
        try
        {
            MovementProductId = row.ProductId;
            MovementProductName = row.Name;
            SelectedType = MovementTypeOption.All[0];
        }
        finally
        {
            _suspendReload = false;
        }

        Tab = InventoryTab.Movements;
        await LoadMovementsAsync(1);
    }

    [RelayCommand]
    private async Task ClearProductFilterAsync()
    {
        _suspendReload = true;
        try
        {
            MovementProductId = null;
            MovementProductName = string.Empty;
        }
        finally
        {
            _suspendReload = false;
        }

        await LoadMovementsAsync(1);
    }

    [RelayCommand]
    private async Task ClearLevelFiltersAsync()
    {
        _suspendReload = true;
        try
        {
            SearchText = string.Empty;
            SelectedCategory = CategoryOption.All;
            IncludeInactive = false;
            LowStockOnly = false;
        }
        finally
        {
            _suspendReload = false;
        }

        await LoadLevelsAsync(1);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (Tab == InventoryTab.Levels)
        {
            await LoadLevelsAsync(LevelsPager.Page);
        }
        else
        {
            await LoadMovementsAsync(MovementsPager.Page);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPreviousLevels))]
    private async Task PreviousLevelsAsync() => await LoadLevelsAsync(LevelsPager.Page - 1);

    [RelayCommand(CanExecute = nameof(CanNextLevels))]
    private async Task NextLevelsAsync() => await LoadLevelsAsync(LevelsPager.Page + 1);

    [RelayCommand(CanExecute = nameof(CanPreviousMovements))]
    private async Task PreviousMovementsAsync() => await LoadMovementsAsync(MovementsPager.Page - 1);

    [RelayCommand(CanExecute = nameof(CanNextMovements))]
    private async Task NextMovementsAsync() => await LoadMovementsAsync(MovementsPager.Page + 1);

    private bool CanAdjustSelected() => SelectedLevel is not null && CanAdjust;

    private bool CanShowHistory() => SelectedLevel is not null;

    private bool CanPreviousLevels() => LevelsPager.CanPrevious;

    private bool CanNextLevels() => LevelsPager.CanNext;

    private bool CanPreviousMovements() => MovementsPager.CanPrevious;

    private bool CanNextMovements() => MovementsPager.CanNext;

    private void QueueLevelsReload()
    {
        if (!_suspendReload)
        {
            PendingLoad = LoadLevelsAsync(1);
        }
    }

    private void QueueMovementsReload()
    {
        if (!_suspendReload)
        {
            PendingLoad = LoadMovementsAsync(1);
        }
    }

    private async Task LoadLevelsAsync(int page)
    {
        _levelsCts?.Cancel();
        using var cts = new CancellationTokenSource();
        _levelsCts = cts;
        var ct = cts.Token;
        IsLoading = true;
        LoadError = null;
        try
        {
            var term = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim();
            var culture = _localization.FormattingCulture;
            var selectedId = SelectedLevel?.ProductId;
            var result = await _dispatcher.QueryAsync(
                new GetStockLevelsQuery(term, SelectedCategory.Id, IncludeInactive, Math.Max(1, page), LevelsPager.PageSize, LowStockOnly), ct).ConfigureAwait(true);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (result.IsFailure)
            {
                LoadError = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Stock.Load.Failed");
                return;
            }

            Replace(Levels, result.Value.Items.Select(row => new StockLevelRowViewModel(row, culture)));
            LevelsPager.Update(result.Value);
        

            LevelsLoaded = true;
            SelectedLevel = Levels.FirstOrDefault(row => row.ProductId == selectedId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLoadFailed(exception);
            LoadError = LocalizedText.Of("Stock.Load.Failed");
        }
        finally
        {
            if (ReferenceEquals(_levelsCts, cts))
            {
                IsLoading = false;
            }

            OnPropertyChanged(nameof(IsLevelsEmpty));
            OnPropertyChanged(nameof(LevelsHaveNoMatches));
            PreviousLevelsCommand.NotifyCanExecuteChanged();
            NextLevelsCommand.NotifyCanExecuteChanged();
            if (ReferenceEquals(_levelsCts, cts))
            {
                _levelsCts = null;
            }
        }
    }

    private async Task LoadMovementsAsync(int page)
    {
        _movementsCts?.Cancel();
        using var cts = new CancellationTokenSource();
        _movementsCts = cts;
        var ct = cts.Token;
        IsLoading = true;
        LoadError = null;
        try
        {
            var types = SelectedType.Type is { } type ? new[] { type } : null;
            var result = await _dispatcher.QueryAsync(
                new GetStockMovementsQuery(MovementProductId, null, null, types, Math.Max(1, page), MovementsPager.PageSize), ct).ConfigureAwait(true);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (result.IsFailure)
            {
                LoadError = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Stock.Load.Failed");
                return;
            }

            var culture = _localization.FormattingCulture;
            var zone = _time.LocalTimeZone;
            Replace(Movements, result.Value.Items.Select(row => new StockMovementRowViewModel(row, culture, zone)));
            MovementsPager.Update(result.Value);
            MovementsLoaded = true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLoadFailed(exception);
            LoadError = LocalizedText.Of("Stock.Load.Failed");
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsMovementsEmpty));
            PreviousMovementsCommand.NotifyCanExecuteChanged();
            NextMovementsCommand.NotifyCanExecuteChanged();
            if (ReferenceEquals(_movementsCts, cts))
            {
                _movementsCts = null;
            }
        }
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    partial void OnSearchTextChanged(string value) => QueueLevelsReload();

    partial void OnSelectedCategoryChanged(CategoryOption value) => QueueLevelsReload();

    partial void OnIncludeInactiveChanged(bool value) => QueueLevelsReload();

    partial void OnLowStockOnlyChanged(bool value) => QueueLevelsReload();

    partial void OnSelectedTypeChanged(MovementTypeOption value) => QueueMovementsReload();

    [LoggerMessage(Level = LogLevel.Error, Message = "The inventory data could not be loaded.")]
    private partial void LogLoadFailed(Exception exception);
}
