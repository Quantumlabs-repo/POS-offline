using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Application.Pipeline;
using YourPOS.Application.Security;
using YourPOS.Application.Validation;

namespace YourPOS.Application;

public static class DependencyInjection
{
    private static readonly Type[] ScannedDefinitions =
    [
        typeof(ICommandHandler<,>),
        typeof(IQueryHandler<,>),
        typeof(IValidator<>),
    ];

    /// <summary>
    /// Registers the dispatcher, pipeline behaviors, the session context (singleton <see cref="ICurrentUser"/>), the
    /// per-dispatch correlation/authorization context, the override grant store, <see cref="SystemOperationRunner"/>,
    /// and every handler and validator in the Application assembly (ARCHITECTURE §9).
    /// The host must also register logging, <see cref="IClock"/>, <c>ILicenseState</c>, <c>IUnitOfWork</c>,
    /// <c>IIndependentAuditWriter</c> and any <c>IExceptionTranslator</c>s (Infrastructure).
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IDispatcher, Dispatcher>();
        services.TryAddSingleton(sp => new SystemOperationRunner(sp.GetRequiredService<IDispatcher>()));

        services.TryAddSingleton<UserSessionContext>();
        services.TryAddSingleton<ICurrentUser>(sp => sp.GetRequiredService<UserSessionContext>());
        services.TryAddSingleton<IOverrideGrantStore, InMemoryOverrideGrantStore>();
        services.TryAddSingleton<PermissionDenialThrottle>();

        services.TryAddScoped<DispatchContext>();
        services.TryAddScoped<ICorrelationContext>(sp => sp.GetRequiredService<DispatchContext>());
        services.TryAddScoped<IAuthorizationContext>(sp => sp.GetRequiredService<DispatchContext>());

        // The shared stock-posting path (Phase 5; used by purchases, sales and returns): scoped with the unit of work.
        services.TryAddScoped<IStockPostingService, StockPostingService>();

        // Order is fixed by the dispatcher (ARCHITECTURE §9.2), not by registration order.
        services.TryAddTransient(typeof(CorrelationBehavior<,>));
        services.TryAddTransient(typeof(ValidationBehavior<,>));
        services.TryAddTransient(typeof(AuthorizationBehavior<,>));
        services.TryAddTransient(typeof(LicensePolicyBehavior<,>));
        services.TryAddTransient(typeof(TransactionBehavior<,>));

        return services.AddApplicationHandlersFrom(typeof(AssemblyMarker).Assembly);
    }

    /// <summary>
    /// Registers (transient) every concrete <see cref="ICommandHandler{TCommand,TResult}"/>,
    /// <see cref="IQueryHandler{TQuery,TResult}"/> and <see cref="IValidator{T}"/> found in <paramref name="assembly"/>.
    /// Safe to call more than once for the same assembly.
    /// </summary>
    public static IServiceCollection AddApplicationHandlersFrom(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);

        foreach (var type in assembly.GetTypes())
        {
            if (!type.IsClass || type.IsAbstract || type.ContainsGenericParameters)
            {
                continue;
            }

            foreach (var contract in type.GetInterfaces())
            {
                if (contract.IsGenericType && ScannedDefinitions.Contains(contract.GetGenericTypeDefinition()))
                {
                    services.TryAddEnumerable(ServiceDescriptor.Transient(contract, type));
                }
            }
        }

        return services;
    }
}
