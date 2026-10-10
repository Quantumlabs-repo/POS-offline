using System.Reflection;
using YourPOS.Application.Authorization;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// Reflection checks for the command/query contracts of ARCHITECTURE §9.2. Each method takes the types to inspect so
/// the checks run against the src assemblies and, in self-tests, against test-local fakes.
/// </summary>
internal static class UseCaseContracts
{
    /// <summary>The only commands allowed to carry [CommitsOnFailure] (ARCHITECTURE §9.2, R4).</summary>
    public static readonly IReadOnlySet<string> CommitsOnFailureCommands = new HashSet<string>(StringComparer.Ordinal)
    {
        "LoginCommand", "UnlockSessionCommand", "RequestOverrideCommand", "RecoverOwnerPasswordCommand", "ChangeOwnPasswordCommand",
    };

    /// <summary>
    /// Commands that change financial or stock data and must be [Transactional] (ARCHITECTURE §8 list of
    /// single-transaction operations).
    /// </summary>
    public static readonly IReadOnlySet<string> FinancialOrStockCommands = new HashSet<string>(StringComparer.Ordinal)
    {
        "CompleteSaleCommand", "ReceivePurchaseCommand", "ProcessReturnCommand", "AdjustStockCommand",
        "CorrectAverageCostCommand", "OpenCashSessionCommand", "RecordCashMovementCommand", "CloseCashSessionCommand",
        "CreateExpenseCommand", "VoidExpenseCommand",
    };

    private static readonly Type[] AuthorizationAttributes =
    [
        typeof(RequiresPermissionAttribute), typeof(RequiresAuthenticatedUserAttribute), typeof(AllowAnonymousAttribute),
    ];

    public static bool IsCommand(Type type) => IsConcrete(type) && ImplementsGeneric(type, typeof(ICommand<>));

    public static bool IsQuery(Type type) => IsConcrete(type) && ImplementsGeneric(type, typeof(IQuery<>));

    public static List<string> HandlerViolations(IReadOnlyCollection<Type> types)
    {
        var handledMessages = types
            .Where(IsConcrete)
            .SelectMany(type => type.GetInterfaces())
            .Where(i => i.IsGenericType
                        && (i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)
                            || i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)))
            .Select(i => i.GetGenericArguments()[0])
            .ToList();

        return types
            .Where(type => IsCommand(type) || IsQuery(type))
            .Select(message => (message, count: handledMessages.Count(handled => handled == message)))
            .Where(entry => entry.count != 1)
            .Select(entry => $"{entry.message.FullName} has {entry.count} handlers (expected exactly 1).")
            .ToList();
    }

    public static List<string> AuthorizationViolations(IReadOnlyCollection<Type> types)
        => types
            .Where(type => IsCommand(type) || IsQuery(type))
            .Select(message => (message, count: AuthorizationAttributes.Count(attribute => message.IsDefined(attribute, inherit: false))))
            .Where(entry => entry.count != 1)
            .Select(entry => $"{entry.message.FullName} has {entry.count} authorization declarations (expected exactly 1 of RequiresPermission / RequiresAuthenticatedUser / AllowAnonymous).")
            .ToList();

    public static List<string> SystemOperationViolations(IReadOnlyCollection<Type> types)
        => types
            .Where(type => type.IsDefined(typeof(SystemOperationAttribute), inherit: false)
                           && !type.IsDefined(typeof(RequiresPermissionAttribute), inherit: false))
            .Select(type => $"{type.FullName} has [SystemOperation] without [RequiresPermission].")
            .ToList();

    public static List<string> CommitsOnFailureViolations(IReadOnlyCollection<Type> types)
        => types
            .Where(type => type.IsDefined(typeof(CommitsOnFailureAttribute), inherit: false)
                           && !CommitsOnFailureCommands.Contains(type.Name))
            .Select(type => $"{type.FullName} has [CommitsOnFailure] but is not one of {string.Join(", ", CommitsOnFailureCommands)}.")
            .ToList();

    public static List<string> TransactionalViolations(IReadOnlyCollection<Type> types)
        => types
            .Where(type => IsCommand(type)
                           && FinancialOrStockCommands.Contains(type.Name)
                           && !type.IsDefined(typeof(TransactionalAttribute), inherit: false))
            .Select(type => $"{type.FullName} changes financial or stock data and must carry [Transactional].")
            .ToList();

    private static bool IsConcrete(Type type) => !type.IsAbstract && !type.IsInterface && !type.IsGenericTypeDefinition;

    private static bool ImplementsGeneric(Type type, Type openInterface)
        => type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == openInterface);
}

internal static class TypeCollections
{
    public static IReadOnlyCollection<Type> From(IEnumerable<Assembly> assemblies)
        => assemblies.SelectMany(TestSupport.SourceAssemblies.LoadableTypes).ToList();
}
