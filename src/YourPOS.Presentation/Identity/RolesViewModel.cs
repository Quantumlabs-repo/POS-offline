using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Authorization;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Identity;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// The Roles page (Administration, <c>roles.manage</c>, Owner only): the three system roles and their permissions grouped by
/// area. The Owner role is read-only; Owner-reserved permissions (settings, backup restore, license, roles...) can never be
/// given to another role; saving a Manager or Cashier role confirms with the Owner's password (step-up). Changes apply at
/// that role's next sign-in (SECURITY.md §6.1).
/// </summary>
public sealed partial class RolesViewModel : ObservableObject, INavigationAware
{
    private readonly IDispatcher _dispatcher;
    private readonly IDialogService _dialogs;
    private readonly IErrorPresenter _errors;
    private readonly IStatusMessageService _status;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<RolesViewModel> _logger;
    private IReadOnlyList<RoleSummary> _summaries = [];
    private HashSet<string> _saved = [];

    public RolesViewModel(
        IDispatcher dispatcher,
        IDialogService dialogs,
        IErrorPresenter errors,
        IStatusMessageService status,
        ICurrentUser currentUser,
        ILogger<RolesViewModel> logger)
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

    public ObservableCollection<RoleOption> Roles { get; } = [];

    public ObservableCollection<PermissionGroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    private RoleOption? _selectedRole;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    private LocalizedText? _loadError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RevertCommand))]
    private bool _isDirty;

    /// <summary>The selected role's permissions can be edited (not the Owner role).</summary>
    [ObservableProperty]
    private bool _isEditable;

    public bool HasLoadError => LoadError is not null;

    public bool IsOwnerSelected => SelectedRole?.Id == SystemRoles.OwnerId;

    public Task OnNavigatedToAsync(object? parameter, CancellationToken ct) => LoadAsync(ct);

    partial void OnSelectedRoleChanged(RoleOption? value)
    {
        OnPropertyChanged(nameof(IsOwnerSelected));
        BuildGroups();
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync(CancellationToken.None);

    [RelayCommand(CanExecute = nameof(IsDirty))]
    private void Revert() => BuildGroups();

    [RelayCommand(CanExecute = nameof(IsDirty))]
    private async Task SaveAsync()
    {
        if (SelectedRole is not { } role)
        {
            return;
        }

        string[] granted = [.. Groups.SelectMany(group => group.Items).Where(item => item.IsGranted).Select(item => item.Code).Order(StringComparer.Ordinal)];
        var dialog = new ConfirmWithPasswordDialogViewModel(
            LocalizedText.Of("Roles.Save.Title"),
            new LocalizedText("Roles.Save.Message", new Dictionary<string, object> { ["role"] = role.Label }),
            LocalizedText.Of("Roles.Save.Button"),
            isDestructive: false,
            PermissionCodes.RolesManage,
            nameof(UpdateRolePermissionsCommand),
            async grant => await _dispatcher.SendAsync(new UpdateRolePermissionsCommand(role.Id, granted, grant)),
            _dispatcher,
            _errors,
            _currentUser);
        if (await _dialogs.ShowAsync(dialog))
        {
            _status.Post(new StatusMessage(LocalizedText.Of("Roles.Status.Saved"), StatusSeverity.Success));
            await LoadAsync(CancellationToken.None);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        IsLoading = true;
        LoadError = null;
        try
        {
            var result = await _dispatcher.QueryAsync(new ListRolesQuery(), ct);
            if (result.IsFailure)
            {
                LoadError = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Roles.Load.Failed");
                return;
            }

            _summaries = result.Value;
            var selectedId = SelectedRole?.Id;
            Roles.Clear();
            foreach (var option in _summaries.Select(RoleOption.From))
            {
                Roles.Add(option);
            }

            SelectedRole = Roles.FirstOrDefault(role => role.Id == selectedId) ?? Roles.FirstOrDefault();
            BuildGroups();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLoadFailed(exception);
            LoadError = LocalizedText.Of("Roles.Load.Failed");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void BuildGroups()
    {
        Groups.Clear();
        var summary = _summaries.FirstOrDefault(role => role.Id == SelectedRole?.Id);
        if (summary is null)
        {
            IsEditable = false;
            IsDirty = false;
            return;
        }

        var isOwner = summary.Id == SystemRoles.OwnerId;
        IsEditable = !isOwner;
        _saved = [.. summary.Permissions];
        foreach (var area in PermissionCatalog.All.GroupBy(definition => definition.Code[..definition.Code.IndexOf('.', StringComparison.Ordinal)]))
        {
            var items = area.Select(definition => new PermissionItemViewModel(
                definition,
                isOwner || _saved.Contains(definition.Code),
                isEditable: !isOwner && !definition.IsOwnerReserved,
                OnItemChanged)).ToList();
            Groups.Add(new PermissionGroupViewModel(LocalizedText.Of("PermissionGroup." + area.Key), items));
        }

        IsDirty = false;
    }

    private void OnItemChanged()
        => IsDirty = IsEditable && !Groups.SelectMany(group => group.Items).Where(item => item.IsGranted).Select(item => item.Code).ToHashSet(StringComparer.Ordinal).SetEquals(_saved);

    [LoggerMessage(Level = LogLevel.Error, Message = "The roles could not be loaded.")]
    private partial void LogLoadFailed(Exception exception);
}
