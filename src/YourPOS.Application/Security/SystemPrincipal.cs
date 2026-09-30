using YourPOS.Application.Abstractions;

namespace YourPOS.Application.Security;

/// <summary>
/// The fixed principal of the two headless entry points (scheduled backup, session-close backup; ARCHITECTURE §9.2,
/// R5): no user, no session, <see cref="IsSystem"/> = true. Holds only the permission of the one command it runs.
/// Internal: the only way to obtain it is <see cref="SystemOperationRunner"/>.
/// </summary>
internal sealed class SystemPrincipal(string? grantedPermission) : ICurrentUser
{
    private readonly string? _grantedPermission = grantedPermission;

    public bool IsAuthenticated => false;

    public bool IsSystem => true;

    public Guid? UserId => null;

    public Guid? SessionId => null;

    public string? Username => null;

    public bool Has(string permission) => _grantedPermission is not null && string.Equals(permission, _grantedPermission, StringComparison.Ordinal);
}

/// <summary>
/// Flows the system principal through exactly one <see cref="SystemOperationRunner"/> call. The <see cref="AsyncLocal{T}"/>
/// holds a mutable box that is emptied when the scope is disposed, so anything that captured the execution context during
/// the call and outlives it (a fire-and-forget task, a timer or change-token callback registered by a singleton first
/// resolved inside the call) no longer runs as the system principal once the call has ended.
/// </summary>
internal static class SystemPrincipalScope
{
    private static readonly AsyncLocal<Holder?> Ambient = new();

    public static SystemPrincipal? Current => Ambient.Value?.Principal;

    public static IDisposable Enter(SystemPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var previous = Ambient.Value;
        var holder = new Holder { Principal = principal };
        Ambient.Value = holder;
        return new Restore(holder, previous);
    }

    private sealed class Holder
    {
        private SystemPrincipal? _principal;

        public SystemPrincipal? Principal
        {
            get => Volatile.Read(ref _principal);
            set => Volatile.Write(ref _principal, value);
        }
    }

    private sealed class Restore(Holder holder, Holder? previous) : IDisposable
    {
        public void Dispose()
        {
            holder.Principal = null;
            Ambient.Value = previous;
        }
    }
}
