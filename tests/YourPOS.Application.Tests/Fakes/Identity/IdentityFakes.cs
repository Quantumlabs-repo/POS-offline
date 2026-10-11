using System.Collections.Concurrent;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Authorization;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Tests.Fakes.Identity;

/// <summary>
/// A deterministic, instant hasher. Hash format <c>$fake$v=1$&lt;secret&gt;</c>; hashes created with
/// <see cref="LegacyHashOf"/> verify but report <see cref="PasswordVerificationResult.SucceededRehashNeeded"/>; any other
/// prefix is <see cref="PasswordVerificationResult.UnsupportedFormat"/>. Records dummy verifications (timing equalization).
/// </summary>
public sealed class FakePasswordHasher : IPasswordHasher
{
    private const string Current = "$fake$v=1$";
    private const string Legacy = "$fake$v=0$";
    private int _dummyVerifications;
    private int _verifications;

    public int DummyVerifications => _dummyVerifications;

    public int Verifications => _verifications;

    public static string HashOf(string secret) => Current + secret;

    public static string LegacyHashOf(string secret) => Legacy + secret;

    public Task<string> HashAsync(string secret, CancellationToken ct) => Task.FromResult(HashOf(secret));

    public Task<PasswordVerificationResult> VerifyAsync(string secret, string encodedHash, CancellationToken ct)
    {
        Interlocked.Increment(ref _verifications);
        if (encodedHash.StartsWith(Current, StringComparison.Ordinal))
        {
            return Task.FromResult(encodedHash[Current.Length..] == secret ? PasswordVerificationResult.Succeeded : PasswordVerificationResult.Failed);
        }

        if (encodedHash.StartsWith(Legacy, StringComparison.Ordinal))
        {
            return Task.FromResult(encodedHash[Legacy.Length..] == secret ? PasswordVerificationResult.SucceededRehashNeeded : PasswordVerificationResult.Failed);
        }

        return Task.FromResult(PasswordVerificationResult.UnsupportedFormat);
    }

    public Task PerformDummyVerificationAsync(string secret, CancellationToken ct)
    {
        Interlocked.Increment(ref _dummyVerifications);
        return Task.CompletedTask;
    }
}

/// <summary>
/// In-memory users, roles and the recovery row behind <see cref="IUserRepository"/>, <see cref="IRoleRepository"/>,
/// <see cref="IOwnerRecoveryStore"/> and <see cref="IIdentityQueries"/>. Entities are shared instances, so changes a
/// handler makes are visible immediately ("tracked"); whether they were saved is checked through FakeUnitOfWork events.
/// The three system roles are seeded with the default permission sets.
/// </summary>
public sealed class FakeIdentityStore : IUserRepository, IRoleRepository, IOwnerRecoveryStore, IIdentityQueries
{
    private readonly ConcurrentDictionary<Guid, User> _users = new();
    private readonly ConcurrentDictionary<Guid, Role> _roles = new();
    private readonly IClock _clock;

    public FakeIdentityStore(IClock clock)
    {
        _clock = clock;
        var now = clock.UtcNow;
        _roles[SystemRoles.OwnerId] = Role.CreateSystem(SystemRoles.OwnerId, SystemRoles.OwnerName, PermissionCatalog.DefaultPermissionsFor(SystemRole.Owner), now);
        _roles[SystemRoles.ManagerId] = Role.CreateSystem(SystemRoles.ManagerId, SystemRoles.ManagerName, PermissionCatalog.DefaultPermissionsFor(SystemRole.Manager), now);
        _roles[SystemRoles.CashierId] = Role.CreateSystem(SystemRoles.CashierId, SystemRoles.CashierName, PermissionCatalog.DefaultPermissionsFor(SystemRole.Cashier), now);
    }

    public IReadOnlyCollection<User> Users => [.. _users.Values];

    public OwnerRecoveryState? Recovery { get; set; }

    /// <summary>Recovery hashes staged through <see cref="SetCodeAsync"/>, in order.</summary>
    public List<string> StagedRecoveryHashes { get; } = [];

    public Role RoleOf(Guid roleId) => _roles[roleId];

    /// <summary>Adds a user whose password is <paramref name="password"/> (fake hash); returns the tracked instance.</summary>
    public User Seed(string username, Guid roleId, string password = "correct horse battery", bool active = true, string? language = null)
    {
        var user = User.Create(Username.Parse(username), username, FakePasswordHasher.HashOf(password), roleId, language, _clock.UtcNow);
        if (!active)
        {
            user.Deactivate(_clock.UtcNow);
        }

        _users[user.Id] = user;
        return user;
    }

    public Task<User?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(_users.GetValueOrDefault(id));

    public Task<User?> FindByUsernameAsync(Username username, CancellationToken ct)
        => Task.FromResult(_users.Values.FirstOrDefault(user => user.Username.Equals(username)));

    public Task<bool> AnyAsync(CancellationToken ct) => Task.FromResult(!_users.IsEmpty);

    public Task<bool> UsernameExistsAsync(Username username, Guid? excludingUserId, CancellationToken ct)
        => Task.FromResult(_users.Values.Any(user => user.Username.Equals(username) && user.Id != excludingUserId));

    public Task<int> CountActiveOwnersAsync(Guid? excludingUserId, CancellationToken ct)
        => Task.FromResult(_users.Values.Count(user => user.IsActive && user.RoleId == SystemRoles.OwnerId && user.Id != excludingUserId));

    public void Add(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        _users[user.Id] = user;
    }

    Task<Role?> IRoleRepository.GetAsync(Guid id, CancellationToken ct) => Task.FromResult(_roles.GetValueOrDefault(id));

    public Task<IReadOnlySet<string>> GetPermissionCodesAsync(Guid roleId, CancellationToken ct)
        => Task.FromResult<IReadOnlySet<string>>(_roles.TryGetValue(roleId, out var role)
            ? role.Permissions.Select(link => link.PermissionCode).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal));

    Task<OwnerRecoveryState?> IOwnerRecoveryStore.GetAsync(CancellationToken ct) => Task.FromResult(Recovery);

    public Task SetCodeAsync(string codeHash, DateTimeOffset now, CancellationToken ct)
    {
        StagedRecoveryHashes.Add(codeHash);
        Recovery = new OwnerRecoveryState(codeHash, 0, null, now);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<UserSummary>> ListUsersAsync(bool includeInactive, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<UserSummary>>([.. _users.Values
            .Where(user => includeInactive || user.IsActive)
            .OrderBy(user => user.Username.Value, StringComparer.OrdinalIgnoreCase)
            .Select(Summarize)]);

    public Task<UserSummary?> GetUserAsync(Guid userId, CancellationToken ct)
        => Task.FromResult(_users.TryGetValue(userId, out var user) ? Summarize(user) : null);

    public Task<IReadOnlyList<RoleSummary>> ListRolesAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RoleSummary>>([.. SystemRoles.All.Select(id => _roles[id]).Select(role => new RoleSummary(
            role.Id, role.Name, role.IsSystem, [.. role.Permissions.Select(link => link.PermissionCode).Order(StringComparer.Ordinal)]))]);

    private static UserSummary Summarize(User user) => new(
        user.Id, user.Username.Value, user.DisplayName, user.RoleId, user.IsActive, user.PreferredLanguage, user.MustChangePassword,
        user.FailedLoginCount, user.LockedUntil, user.LastFailedLoginAt, user.CreatedAt, user.UpdatedAt);
}

/// <summary>Records staged audit entries (they "commit" with FakeUnitOfWork's Save/Commit).</summary>
public sealed class RecordingAuditTrail : IAuditTrail
{
    private readonly ConcurrentQueue<AuditEntry> _staged = new();

    public IReadOnlyList<AuditEntry> Staged => [.. _staged];

    /// <summary>Alias of <see cref="Staged"/>.</summary>
    public IReadOnlyList<AuditEntry> Entries => Staged;

    public void Stage(AuditEntry entry) => _staged.Enqueue(entry);

    public IReadOnlyList<AuditEntry> OfType(string eventType) => [.. Staged.Where(entry => entry.EventType == eventType)];
}

/// <summary>Records first-run setup lock acquisitions.</summary>
public sealed class FakeFirstRunSetupLock : IFirstRunSetupLock
{
    private int _acquisitions;

    public int Acquisitions => _acquisitions;

    public Task AcquireAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _acquisitions);
        return Task.CompletedTask;
    }
}

/// <summary>Settable business settings; records the staged first-run setup.</summary>
public sealed class FakeBusinessSettingsStore : IBusinessSettingsStore
{
    public StoreSettings Store { get; set; } = new("Corner Shop", "", "", "UTC", "en");

    public SecuritySettings Security { get; set; } = new(10);

    public InitialBusinessSetup? StagedSetup { get; private set; }

    public Guid? StagedBy { get; private set; }

    public Task<StoreSettings> GetStoreAsync(CancellationToken ct) => Task.FromResult(Store);

    public Task<SecuritySettings> GetSecurityAsync(CancellationToken ct) => Task.FromResult(Security);

    public Task StageInitialSetupAsync(InitialBusinessSetup setup, Guid updatedByUserId, DateTimeOffset now, CancellationToken ct)
    {
        StagedSetup = setup;
        StagedBy = updatedByUserId;
        return Task.CompletedTask;
    }
}
