using YourPOS.Application.Abstractions;

namespace YourPOS.Application.Security;

/// <summary>
/// The in-memory, single active user session of this app instance (ARCHITECTURE §9.3, SECURITY.md §6.1), registered
/// as the singleton <see cref="ICurrentUser"/>. Nothing is persisted: restarting the app requires a new login.
/// Phase 4's LoginCommand / LogoutCommand handlers call <see cref="BeginSession"/> and <see cref="EndSession"/>.
/// Inside a <see cref="SystemOperationRunner"/> call it reports the system principal instead (R5).
/// </summary>
public sealed class UserSessionContext : ICurrentUser
{
    private readonly Lock _gate = new();
    private UserSession? _session;

    /// <summary>Raised after a session begins or ends (the UI refreshes permission-dependent state).</summary>
    public event EventHandler? SessionChanged;

    /// <summary>The active user session, or null when nobody is signed in.</summary>
    public UserSession? Session
    {
        get
        {
            lock (_gate)
            {
                return _session;
            }
        }
    }

    public bool IsAuthenticated => SystemPrincipalScope.Current is null && Session is not null;

    public bool IsSystem => SystemPrincipalScope.Current is not null;

    public Guid? UserId => SystemPrincipalScope.Current is null ? Session?.UserId : null;

    public Guid? SessionId => SystemPrincipalScope.Current is null ? Session?.SessionId : null;

    public string? Username => SystemPrincipalScope.Current is null ? Session?.Username : null;

    public bool Has(string permission)
    {
        ArgumentNullException.ThrowIfNull(permission);
        var system = SystemPrincipalScope.Current;
        return system is not null ? system.Has(permission) : Session?.Permissions.Contains(permission) == true;
    }

    /// <summary>Starts the session. Exactly one session may be active; end the previous one first (switch user).</summary>
    public UserSession BeginSession(Guid userId, Guid sessionId, string username, IEnumerable<string> permissions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentNullException.ThrowIfNull(permissions);

        var session = new UserSession(sessionId, userId, username, permissions.ToHashSet(StringComparer.Ordinal));
        lock (_gate)
        {
            if (_session is not null)
            {
                throw new InvalidOperationException("A user session is already active; end it before beginning another.");
            }

            _session = session;
        }

        SessionChanged?.Invoke(this, EventArgs.Empty);
        return session;
    }

    /// <summary>Ends the active session, if any. Returns the session that ended.</summary>
    public UserSession? EndSession()
    {
        UserSession? ended;
        lock (_gate)
        {
            ended = _session;
            _session = null;
        }

        if (ended is not null)
        {
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }

        return ended;
    }
}
