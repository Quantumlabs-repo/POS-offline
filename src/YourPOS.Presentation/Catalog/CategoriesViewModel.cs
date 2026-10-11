using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Catalog;

/// <summary>
/// The Categories page (Operations, <c>products.view</c> to open, <c>categories.manage</c> to change): list, add, rename and
/// activate or deactivate. A category is never deleted; deactivating keeps its products. Names are unique ignoring case
/// (the Application layer checks; a duplicate shows inside the name prompt).
/// </summary>
public sealed partial class CategoriesViewModel : ObservableObject, INavigationAware
{
    private const int MaxNameLength = 100;

    private readonly IDispatcher _dispatcher;
    private readonly IDialogService _dialogs;
    private readonly IErrorPresenter _errors;
    private readonly IStatusMessageService _status;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<CategoriesViewModel> _logger;
    private IReadOnlyList<CategoryRowViewModel> _all = [];

    public CategoriesViewModel(
        IDispatcher dispatcher,
        IDialogService dialogs,
        IErrorPresenter errors,
        IStatusMessageService status,
        ICurrentUser currentUser,
        ILogger<CategoriesViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(logger);
        _dispatcher = dispatcher;
        _dialogs = dialogs;
        _errors = errors;
        _status = status;
        _currentUser = currentUser;
        _logger = logger;
    }

    public ObservableCollection<CategoryRowViewModel> Rows { get; } = [];

    public bool CanManage => _currentUser.Has(PermissionCodes.CategoriesManage);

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
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(ToggleActiveCommand))]
    private CategoryRowViewModel? _selected;

    public bool HasLoadError => LoadError is not null;

    public bool IsEmpty => HasLoaded && !IsLoading && _all.Count == 0;

    public bool HasNoMatches => HasLoaded && !IsLoading && _all.Count > 0 && Rows.Count == 0;

    public Task OnNavigatedToAsync(object? parameter, CancellationToken ct) => LoadAsync(ct);

    [RelayCommand(CanExecute = nameof(CanManage))]
    private async Task AddAsync()
    {
        var name = await PromptNameAsync("Categories.Add.Title", string.Empty, null);
        if (name is not null)
        {
            await SendAsync(new CreateCategoryCommand(name), "Categories.Done.Added");
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelected))]
    private async Task RenameAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var name = await PromptNameAsync("Categories.Rename.Title", row.Name, row.Id);
        if (name is not null && !string.Equals(name, row.Name, StringComparison.Ordinal))
        {
            await SendAsync(new UpdateCategoryCommand(row.Id, name), "Categories.Done.Renamed");
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelected))]
    private async Task ToggleActiveAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        await SendAsync(
            new SetCategoryActiveCommand(row.Id, !row.IsActive),
            row.IsActive ? "Categories.Done.Deactivated" : "Categories.Done.Activated");
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync(CancellationToken.None);

    private bool CanChangeSelected() => Selected is not null && CanManage;

    /// <summary>Asks for a category name; a duplicate or other Application rejection stays inside the prompt.</summary>
    private async Task<string?> PromptNameAsync(string titleKey, string initial, Guid? renaming)
    {
        var prompt = new PromptDialogViewModel(new PromptRequest(
            LocalizedText.Of(titleKey),
            LocalizedText.Of("Categories.Name.Label"),
            LocalizedText.Of("Common.Save.Button"),
            LocalizedText.Of("Common.Cancel.Button"),
            initial,
            MaxNameLength,
            PromptInputDirection.Auto,
            value => ValidateName(value, renaming)));
        var accepted = await _dialogs.ShowAsync(prompt);
        return accepted?.Trim();
    }

    private LocalizedText? ValidateName(string value, Guid? renaming)
    {
        var name = value.Trim();
        if (name.Length == 0 || name.Length > MaxNameLength)
        {
            return LocalizedText.Of("Categories.Name.Invalid");
        }

        var duplicate = _all.Any(row => row.Id != renaming && string.Equals(row.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
        return duplicate ? LocalizedText.Of("Error.Catalog.DuplicateCategoryName") : null;
    }

    private async Task SendAsync<TResult>(ICommand<TResult> command, string doneKey)
    {
        var result = await _dispatcher.SendAsync(command);
        if (result.IsFailure)
        {
            _status.Post(new StatusMessage(_errors.Present(result.Error).Inline ?? LocalizedText.Of("Categories.Failed"), StatusSeverity.Error));
            return;
        }

        _status.Post(new StatusMessage(LocalizedText.Of(doneKey), StatusSeverity.Success));
        await LoadAsync(CancellationToken.None);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        IsLoading = true;
        LoadError = null;
        try
        {
            var result = await _dispatcher.QueryAsync(new ListCategoriesQuery(), ct).ConfigureAwait(true);
            if (result.IsFailure)
            {
                LoadError = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Categories.Load.Failed");
                return;
            }

            var selectedId = Selected?.Id;
            _all = [.. result.Value.Select(category => new CategoryRowViewModel(category))];
            HasLoaded = true;
            ApplyFilter();
            Selected = Rows.FirstOrDefault(row => row.Id == selectedId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLoadFailed(exception);
            LoadError = LocalizedText.Of("Categories.Load.Failed");
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(HasNoMatches));
        }
    }

    private void ApplyFilter()
    {
        var needle = SearchText.Trim();
        Rows.Clear();
        foreach (var row in _all.Where(row => needle.Length == 0 || row.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)))
        {
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [LoggerMessage(Level = LogLevel.Error, Message = "The category list could not be loaded.")]
    private partial void LogLoadFailed(Exception exception);
}
