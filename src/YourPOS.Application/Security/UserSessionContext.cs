using YourPOS.Application.Abstractions;

namespace YourPOS.Application.Security;

/// <summary>
/// The in-memory, single active user session of this app instance (ARCHITECTURE §9.3, SECURITY.md §6.1), registered
/// as the singleton <see cref="ICurrentUser"/>. Nothing is persisted: restarting the app requires a new login.
/// The Identity handlers (LoginCommand, LogoutCommand, LockSessionCommand, UnlockSessionCommand, ChangeOwnPassword,
/// ChangeOwnLanguage) are the only writers; they change it only after their database work has been saved.
/// Inside a <see cref="SystemOperationRunner"/> call it reports the system principal instead (R5).
/// </summary>
public sealed class UserSessionContext : ICurrentUser
{
    private readonly Lock _gate = new();
    private UserSession? _session;
    private bool _isLocked;
    private bool _mustChangePassword;
    private string? _preferredLanguage;

    /// <summary>Raised after a session begins, ends, is locked or unlocked, or its mutable state changes.</summary>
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

    /// <summary>The signed-in user's role id, or null (no session, system principal).</summary>
    public Guid? RoleId => SystemPrincipalScope.Current is null && Session is { } session ? session.RoleId : null;

    /// <summary>The session is locked (idle lock, lock shortcut, Windows lock; SECURITY.md §6.2).</summary>
    public bool IsLocked
    {
        get
        {
            lock (_gate)
            {
                return SystemPrincipalScope.Current is null && _session is not null && _isLocked;
            }
        }
    }

    /// <summary>The user signed in with a temporary password and must change it before doing anything else (§5.3).</summary>
    public bool MustChangePassword
    {
        get
        {
            lock (_gate)
            {
                return SystemPrincipalScope.Current is null && _session is not null && _mustChangePassword;
            }
        }
    }

    /// <summary>The signed-in user's stored preferred UI language (<c>en</c>/<c>ar</c>), or null for the store default.</summary>
    public string? PreferredLanguage
    {
        get
        {
            lock (_gate)
            {
                return _session is null ? null : _preferredLanguage;
            }
        }
    }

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
        return BeginSession(new UserSession(sessionId, userId, username, permissions.ToHashSet(StringComparer.Ordinal)));
    }

    /// <summary>
    /// Starts <paramref name="session"/> (unlocked). Exactly one session may be active; end the previous one first.
    /// </summary>
    public UserSession BeginSession(UserSession session, bool mustChangePassword = false, string? preferredLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(session.Username, nameof(session));
        var snapshot = session with { Permissions = session.Permissions.ToHashSet(StringComparer.Ordinal) };
        lock (_gate)
        {
            if (_session is not null)
            {
                throw new InvalidOperationException("A user session is already active; end it before beginning another.");
            }

            _session = snapshot;
            _isLocked = false;
            _mustChangePassword = mustChangePassword;
            _preferredLanguage = preferredLanguage;
        }

        SessionChanged?.Invoke(this, EventArgs.Empty);
        return snapshot;
    }

    /// <summary>Ends the active session, if any. Returns the session that ended.</summary>
    public UserSession? EndSession()
    {
        UserSession? ended;
        lock (_gate)
        {
            ended = _session;
            _session = null;
            _isLocked = false;
            _mustChangePassword = false;
            _preferredLanguage = null;
        }

        if (ended is not null)
        {
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }

        return ended;
    }

    /// <summary>Locks the active session. Returns false when there is no session or it is already locked.</summary>
    public bool Lock() => SetLocked(true);

    /// <summary>Unlocks the active session. Returns false when there is no session or it is not locked.</summary>
    public bool Unlock() => SetLocked(false);

    /// <summary>Clears the must-change-password flag after the user changed their password.</summary>
    public void ClearMustChangePassword() => Mutate(() => _mustChangePassword = false);

    /// <summary>Records the user's new preferred language (ChangeOwnLanguageCommand).</summary>
    public void SetPreferredLanguage(string? preferredLanguage) => Mutate(() => _preferredLanguage = preferredLanguage);

    private bool SetLocked(bool locked)
    {
        lock (_gate)
        {
            if (_session is null || _isLocked == locked)
            {
                return false;
            }

            _isLocked = locked;
        }

        SessionChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void Mutate(Action change)
    {
        lock (_gate)
        {
            if (_session is null)
            {
                return;
            }

            change();
        }

        SessionChanged?.Invoke(this, EventArgs.Empty);
    }
}
