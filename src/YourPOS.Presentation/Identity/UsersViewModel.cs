using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Authorization;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// The Users page (Administration, <c>users.manage</c>): list, search, create, edit, disable/enable, reset password and
/// unlock. Create, edit, disable, enable and reset confirm with the signed-in user's password (step-up, SECURITY.md §6.5).
/// Which buttons are enabled follows the same hierarchy rules the Application layer enforces (never oneself, a Manager
/// only manages Cashiers).
/// </summary>
public sealed partial class UsersViewModel : ObservableObject, INavigationAware
{
    private readonly IDispatcher _dispatcher;
    private readonly IDialogService _dialogs;
    private readonly IErrorPresenter _errors;
    private readonly IStatusMessageService _status;
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _time;
    private readonly ILogger<UsersViewModel> _logger;
    private IReadOnlyList<RoleSummary> _roles = [];
    private IReadOnlyList<UserRowViewModel> _all = [];

    public UsersViewModel(
        IDispatcher dispatcher,
        IDialogService dialogs,
        IErrorPresenter errors,
        IStatusMessageService status,
        ICurrentUser currentUser,
        TimeProvider time,
        ILogger<UsersViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _dispatcher = dispatcher;
        _dialogs = dialogs;
        _errors = errors;
        _status = status;
        _currentUser = currentUser;
        _time = time;
        _logger = logger;
    }

    public ObservableCollection<UserRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(HasNoMatches))]
    private bool _isLoading;

    [ObservableProperty]
    private LocalizedText? _loadError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    private bool _hasLoaded;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _showDisabled = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(ToggleActiveCommand), nameof(ResetPasswordCommand), nameof(UnlockCommand))]
    private UserRowViewModel? _selected;

    public bool HasLoadError => LoadError is not null;

    /// <summary>No users to show and nothing filtered out (cannot normally happen: the signed-in user exists).</summary>
    public bool IsEmpty => HasLoaded && !IsLoading && _all.Count == 0 && LoadError is null;

    /// <summary>The search or the disabled filter hides every row.</summary>
    public bool HasNoMatches => HasLoaded && !IsLoading && _all.Count > 0 && Rows.Count == 0;

    public bool CanSelectedToggle => Selected is { CanManage: true };

    public LocalizedText ToggleLabel => LocalizedText.Of(Selected is { IsActive: false } ? "Users.Enable.Button" : "Users.Disable.Button");

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnShowDisabledChanged(bool value) => ApplyFilter();

    partial void OnLoadErrorChanged(LocalizedText? value) => OnPropertyChanged(nameof(HasLoadError));

    partial void OnSelectedChanged(UserRowViewModel? value)
    {
        OnPropertyChanged(nameof(CanSelectedToggle));
        OnPropertyChanged(nameof(ToggleLabel));
    }

    public Task OnNavigatedToAsync(object? parameter, CancellationToken ct) => LoadAsync(ct);

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync(CancellationToken.None);

    [RelayCommand]
    private async Task AddAsync()
    {
        var dialog = new UserEditorDialogViewModel(null, _roles, _dispatcher, _errors, _currentUser);
        if (await _dialogs.ShowAsync(dialog))
        {
            _status.Post(new StatusMessage(LocalizedText.Of("Users.Done.Created"), StatusSeverity.Success));
            await LoadAsync(CancellationToken.None);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelectedToggle))]
    private async Task EditAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var dialog = new UserEditorDialogViewModel(row.User, _roles, _dispatcher, _errors, _currentUser);
        if (await _dialogs.ShowAsync(dialog))
        {
            _status.Post(new StatusMessage(LocalizedText.Of("Users.Done.Updated"), StatusSeverity.Success));
            await LoadAsync(CancellationToken.None);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelectedToggle))]
    private async Task ToggleActiveAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var disabling = row.IsActive;
        var args = new Dictionary<string, object> { ["name"] = row.DisplayName };
        var dialog = new ConfirmWithPasswordDialogViewModel(
            LocalizedText.Of(disabling ? "Users.Disable.Title" : "Users.Enable.Title"),
            new LocalizedText(disabling ? "Users.Disable.Message" : "Users.Enable.Message", args),
            LocalizedText.Of(disabling ? "Users.Disable.Button" : "Users.Enable.Button"),
            isDestructive: disabling,
            PermissionCodes.UsersManage,
            disabling ? nameof(DisableUserCommand) : nameof(EnableUserCommand),
            async grant => disabling
                ? await _dispatcher.SendAsync(new DisableUserCommand(row.Id, grant))
                : await _dispatcher.SendAsync(new EnableUserCommand(row.Id, grant)),
            _dispatcher,
            _errors,
            _currentUser);
        if (await _dialogs.ShowAsync(dialog))
        {
            _status.Post(new StatusMessage(LocalizedText.Of(disabling ? "Users.Done.Disabled" : "Users.Done.Enabled"), StatusSeverity.Success));
            await LoadAsync(CancellationToken.None);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelectedToggle))]
    private async Task ResetPasswordAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        if (await _dialogs.ShowAsync(new ResetPasswordDialogViewModel(row.Id, row.DisplayName, _dispatcher, _errors, _currentUser)))
        {
            _status.Post(new StatusMessage(LocalizedText.Of("Users.Done.PasswordReset"), StatusSeverity.Success));
            await LoadAsync(CancellationToken.None);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUnlockSelected))]
    private async Task UnlockAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var result = await _dispatcher.SendAsync(new UnlockUserCommand(row.Id));
        if (result.IsFailure)
        {
            var presented = _errors.Present(result.Error);
            _status.Post(new StatusMessage(presented.Inline ?? LocalizedText.Of("Users.Unlock.Failed"), StatusSeverity.Error));
            return;
        }

        _status.Post(new StatusMessage(LocalizedText.Of("Users.Done.Unlocked"), StatusSeverity.Success));
        await LoadAsync(CancellationToken.None);
    }

    private bool CanUnlockSelected() => Selected is { CanUnlock: true };

    private async Task LoadAsync(CancellationToken ct)
    {
        IsLoading = true;
        LoadError = null;
        try
        {
            var roles = await _dispatcher.QueryAsync(new ListRolesQuery(), ct);
            var users = await _dispatcher.QueryAsync(new ListUsersQuery(), ct);
            if (roles.IsFailure || users.IsFailure)
            {
                var error = roles.IsFailure ? roles.Error : users.Error!;
                LoadError = _errors.Present(error).Inline ?? LocalizedText.Of("Users.Load.Failed");
                return;
            }

            _roles = roles.Value;
            var options = _roles.Select(RoleOption.From).ToList();
            var now = _time.GetUtcNow();
            var selectedId = Selected?.Id;
            _all = [.. users.Value.Select(user => new UserRowViewModel(user, options, _currentUser, now))];
            HasLoaded = true;
            ApplyFilter();
            Selected = Rows.FirstOrDefault(row => row.Id == selectedId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLoadFailed(exception);
            LoadError = LocalizedText.Of("Users.Load.Failed");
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
        foreach (var row in _all.Where(row =>
                     (ShowDisabled || row.IsActive)
                     && (needle.Length == 0
                         || row.Username.Contains(needle, StringComparison.OrdinalIgnoreCase)
                         || row.DisplayName.Contains(needle, StringComparison.OrdinalIgnoreCase))))
        {
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The users list could not be loaded.")]
    private partial void LogLoadFailed(Exception exception);
}
