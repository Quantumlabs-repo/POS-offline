using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;

namespace YourPOS.Presentation.Navigation;

/// <summary>
/// <see cref="INavigationService"/> over the DI container. Navigations are serialized: a second request waits for the
/// first (including its veto prompt) to finish, so lifecycle calls never interleave.
/// </summary>
public sealed partial class NavigationService : INavigationService, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly ICurrentUser _user;
    private readonly ILogger<NavigationService> _logger;
    private readonly IReadOnlyList<NavigationDestination> _destinations;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public NavigationService(
        IServiceProvider services,
        IEnumerable<NavigationDestination> destinations,
        ICurrentUser user,
        ILogger<NavigationService> logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(destinations);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(logger);
        _services = services;
        _user = user;
        _logger = logger;
        _destinations = [.. destinations];
    }

    public object? Current { get; private set; }

    public NavigationDestination? CurrentDestination { get; private set; }

    public IReadOnlyList<NavigationDestination> Destinations => _destinations;

    public event EventHandler? Navigated;

    public Task<bool> NavigateToAsync<TViewModel>(object? parameter = null, CancellationToken ct = default)
        where TViewModel : class
    {
        var destination = _destinations.FirstOrDefault(candidate => candidate.ViewModelType == typeof(TViewModel));
        if (destination is null)
        {
            LogUnknownDestination(typeof(TViewModel).Name);
            return Task.FromResult(false);
        }

        return NavigateToAsync(destination, parameter, ct);
    }

    public bool IsPermitted(NavigationDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return destination.RequiredPermission is null || _user.Has(destination.RequiredPermission);
    }

    public async Task<bool> NavigateToAsync(NavigationDestination destination, object? parameter = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        await _gate.WaitAsync(ct);
        try
        {
            if (!IsPermitted(destination))
            {
                LogRefusedNotPermitted(destination.Id);
                return false;
            }

            var previous = Current;
            if (previous is INavigationAware leaving && !await leaving.OnNavigatingFromAsync(ct))
            {
                LogVetoed(destination.Id);
                return false;
            }

            var next = _services.GetRequiredService(destination.ViewModelType);
            (previous as INavigationAware)?.OnNavigatedFrom();

            Current = next;
            CurrentDestination = destination;
            (previous as IDisposable)?.Dispose();
            Navigated?.Invoke(this, EventArgs.Empty);

            if (next is INavigationAware entering)
            {
                await entering.OnNavigatedToAsync(parameter, ct);
            }

            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ResetAsync(bool force = false, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var previous = Current;
            if (previous is null)
            {
                return true;
            }

            if (!force && previous is INavigationAware leaving && !await leaving.OnNavigatingFromAsync(ct))
            {
                return false;
            }

            (previous as INavigationAware)?.OnNavigatedFrom();
            Current = null;
            CurrentDestination = null;
            (previous as IDisposable)?.Dispose();
            Navigated?.Invoke(this, EventArgs.Empty);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Navigation refused: no destination is registered for {ViewModel}.")]
    private partial void LogUnknownDestination(string viewModel);

    [LoggerMessage(Level = LogLevel.Information, Message = "Navigation to {Destination} refused: the signed-in state lacks the required permission.")]
    private partial void LogRefusedNotPermitted(string destination);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Navigation to {Destination} vetoed by the current page.")]
    private partial void LogVetoed(string destination);
}
