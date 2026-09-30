using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using YourPOS.Application.Abstractions;

namespace YourPOS.Infrastructure.Logging;

/// <summary>
/// Adds <c>UserId</c> (never the username, ARCHITECTURE §14) from <see cref="ICurrentUser"/> when it can be resolved from
/// the root container. Resolution is attempted once; a missing or scoped registration simply means no UserId.
/// </summary>
public sealed class CurrentUserIdEnricher(IServiceProvider services) : ILogEventEnricher
{
    public const string PropertyName = "UserId";

    [ThreadStatic]
    private static bool t_resolving;

    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly Lazy<ICurrentUser?> _currentUser = new(() => Resolve(services), LazyThreadSafetyMode.PublicationOnly);

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(propertyFactory);

        // Logging from inside ICurrentUser's own construction must not recurse into resolution.
        if (t_resolving || _services is null)
        {
            return;
        }

        var userId = _currentUser.Value?.UserId;
        if (userId is { } id)
        {
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(PropertyName, id));
        }
    }

    private static ICurrentUser? Resolve(IServiceProvider services)
    {
        t_resolving = true;
        try
        {
            return services.GetService<ICurrentUser>();
        }
        catch (InvalidOperationException)
        {
            // A scoped registration resolved from the root with scope validation on, or a disposed provider.
            return null;
        }
        finally
        {
            t_resolving = false;
        }
    }
}
