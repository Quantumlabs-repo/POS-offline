using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Navigation;

/// <summary>
/// The back-office rail (DESIGN-SYSTEM §8.2): the permitted destinations in fixed order (Operations, divider,
/// Administration), the selected item following navigation, and Ctrl+1..9 activation counting the visible items top to
/// bottom. Items refresh when the session changes. Hiding is a convenience: the Application pipeline enforces.
/// </summary>
public sealed partial class NavigationRailViewModel : ObservableObject, IDisposable
{
    /// <summary>Debug-only destinations (the component gallery) are shown only in Debug builds, even if one were registered in Release.</summary>
    internal const bool IncludesDebugDestinations =
#if DEBUG
        true;
#else
        false;
#endif

    private readonly INavigationService _navigation;
    private readonly UserSessionContext _session;
    private readonly IUiThread _ui;
    private readonly ILogger<NavigationRailViewModel> _logger;
    private bool _syncing;

    public NavigationRailViewModel(
        INavigationService navigation,
        UserSessionContext session,
        IUiThread ui,
        ILogger<NavigationRailViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(logger);
        _navigation = navigation;
        _session = session;
        _ui = ui;
        _logger = logger;
        _navigation.Navigated += OnNavigated;
        _session.SessionChanged += OnSessionChanged;
        Refresh();
    }

    /// <summary>The visible items, top to bottom.</summary>
    public ObservableCollection<NavigationItemViewModel> Items { get; } = [];

    /// <summary>The item of the current destination. Setting it (the user clicked or arrowed) navigates.</summary>
    [ObservableProperty]
    private NavigationItemViewModel? _selectedItem;

    public void Dispose()
    {
        _navigation.Navigated -= OnNavigated;
        _session.SessionChanged -= OnSessionChanged;
    }

    /// <summary>Activates visible item <paramref name="index"/> (0-based; Ctrl+1 is index 0). False when there is no such item or navigation was refused.</summary>
    public async Task<bool> ActivateByIndexAsync(int index, CancellationToken ct = default)
    {
        if (index < 0 || index >= Items.Count)
        {
            return false;
        }

        return await _navigation.NavigateToAsync(Items[index].Destination, null, ct);
    }

    /// <summary>Recomputes the visible items from the registered destinations and the current permissions.</summary>
    public void Refresh()
    {
        _syncing = true;
        try
        {
            var visible = _navigation.Destinations
                .Where(destination => (IncludesDebugDestinations || !destination.IsDebugOnly) && _navigation.IsPermitted(destination))
                .OrderBy(destination => destination.Group)
                .ThenBy(destination => destination.Order)
                .ToList();

            Items.Clear();
            NavigationGroup? previousGroup = null;
            foreach (var destination in visible)
            {
                Items.Add(new NavigationItemViewModel(destination, previousGroup is not null && previousGroup != destination.Group));
                previousGroup = destination.Group;
            }

            SelectedItem = FindItem(_navigation.CurrentDestination);
        }
        finally
        {
            _syncing = false;
        }
    }

    partial void OnSelectedItemChanged(NavigationItemViewModel? value)
    {
        if (_syncing || value is null || ReferenceEquals(value.Destination, _navigation.CurrentDestination))
        {
            return;
        }

        _ = NavigateAsync(value);
    }

    private async Task NavigateAsync(NavigationItemViewModel item)
    {
        try
        {
            if (!await _navigation.NavigateToAsync(item.Destination))
            {
                SyncSelection();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Navigation from the rail to {Destination} failed.", item.Destination.Id);
            SyncSelection();
        }
    }

    private void OnNavigated(object? sender, EventArgs e) => _ui.Post(SyncSelection);

    private void OnSessionChanged(object? sender, EventArgs e) => _ui.Post(Refresh);

    private void SyncSelection()
    {
        _syncing = true;
        try
        {
            SelectedItem = FindItem(_navigation.CurrentDestination);
        }
        finally
        {
            _syncing = false;
        }
    }

    private NavigationItemViewModel? FindItem(NavigationDestination? destination)
        => destination is null ? null : Items.FirstOrDefault(item => item.Destination == destination);
}
