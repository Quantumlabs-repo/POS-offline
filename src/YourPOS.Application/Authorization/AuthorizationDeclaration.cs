using System.Collections.Concurrent;
using System.Reflection;

namespace YourPOS.Application.Authorization;

public enum AuthorizationKind
{
    Permission,
    AuthenticatedUser,
    Anonymous,
}

/// <summary>The (cached) authorization attributes declared on a command or query type (ARCHITECTURE §9.2).</summary>
public sealed record AuthorizationDeclaration(
    AuthorizationKind Kind,
    string? Permission,
    bool IsSystemOperation,
    bool CommitsOnFailure,
    bool IsTransactional)
{
    private static readonly ConcurrentDictionary<Type, AuthorizationDeclaration> Cache = new();

    /// <summary>The command requires step-up re-authentication even when the permission is held (SECURITY.md §6.5).</summary>
    public bool RequiresStepUp { get; init; }

    /// <summary>Admitted while the session is locked (SECURITY.md §6.2).</summary>
    public bool AllowedWhileLocked { get; init; }

    /// <summary>Admitted while the user must still change a temporary password (SECURITY.md §5.3).</summary>
    public bool AllowedBeforePasswordChange { get; init; }

    /// <summary>The request implements <see cref="IGrantBearer"/> and can carry an override/step-up grant id.</summary>
    public bool IsGrantBearer { get; init; }

    /// <summary>
    /// Reads the declaration of <paramref name="requestType"/>. A type without exactly one of
    /// <see cref="RequiresPermissionAttribute"/>, <see cref="RequiresAuthenticatedUserAttribute"/>,
    /// <see cref="AllowAnonymousAttribute"/> is a programming error (deny by default): throws <see cref="InvalidOperationException"/>.
    /// So is <see cref="RequiresStepUpAttribute"/> on a request without a permission or without <see cref="IGrantBearer"/>.
    /// </summary>
    public static AuthorizationDeclaration For(Type requestType)
    {
        ArgumentNullException.ThrowIfNull(requestType);
        return Cache.GetOrAdd(requestType, Read);
    }

    private static AuthorizationDeclaration Read(Type type)
    {
        var permission = type.GetCustomAttribute<RequiresPermissionAttribute>(inherit: false);
        var authenticated = type.IsDefined(typeof(RequiresAuthenticatedUserAttribute), inherit: false);
        var anonymous = type.IsDefined(typeof(AllowAnonymousAttribute), inherit: false);

        var count = (permission is null ? 0 : 1) + (authenticated ? 1 : 0) + (anonymous ? 1 : 0);
        if (count != 1)
        {
            throw new InvalidOperationException(
                $"{type.Name} must declare exactly one of [RequiresPermission], [RequiresAuthenticatedUser] or [AllowAnonymous]; found {count}.");
        }

        if (permission is not null && string.IsNullOrWhiteSpace(permission.Permission))
        {
            throw new InvalidOperationException($"{type.Name} declares [RequiresPermission] with an empty permission code.");
        }

        var kind = permission is not null ? AuthorizationKind.Permission
            : authenticated ? AuthorizationKind.AuthenticatedUser
            : AuthorizationKind.Anonymous;

        var stepUp = type.IsDefined(typeof(RequiresStepUpAttribute), inherit: false);
        var grantBearer = typeof(IGrantBearer).IsAssignableFrom(type);
        if (stepUp && (kind != AuthorizationKind.Permission || !grantBearer))
        {
            throw new InvalidOperationException($"{type.Name} declares [RequiresStepUp] but is not a [RequiresPermission] IGrantBearer.");
        }

        return new AuthorizationDeclaration(
            kind,
            permission?.Permission,
            type.IsDefined(typeof(SystemOperationAttribute), inherit: false),
            type.IsDefined(typeof(CommitsOnFailureAttribute), inherit: false),
            type.IsDefined(typeof(TransactionalAttribute), inherit: false))
        {
            RequiresStepUp = stepUp,
            AllowedWhileLocked = type.IsDefined(typeof(AllowedWhileLockedAttribute), inherit: false),
            AllowedBeforePasswordChange = type.IsDefined(typeof(AllowedBeforePasswordChangeAttribute), inherit: false),
            IsGrantBearer = grantBearer,
        };
    }
}
