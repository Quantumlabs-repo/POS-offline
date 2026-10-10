using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Tests.TestSupport;

/// <summary>Runs posted work inline (the tests are single-threaded).</summary>
internal sealed class ImmediateUiThread : IUiThread
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();
}

/// <summary>An <see cref="IDispatcher"/> answering queries and commands from registered handlers (anything else throws).</summary>
internal sealed class FakeDispatcher : IDispatcher
{
    private readonly Dictionary<Type, Func<object, object>> _queries = [];
    private readonly Dictionary<Type, Func<object, object>> _commands = [];

    public List<object> Queries { get; } = [];

    public void OnQuery<TQuery, TResult>(Func<TQuery, Result<TResult>> handler)
        where TQuery : IQuery<TResult>
        => _queries[typeof(TQuery)] = query => handler((TQuery)query);

    public Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default)
    {
        Queries.Add(query);
        return Task.FromResult((Result<TResult>)_queries[query.GetType()](query));
    }

    public void OnCommand<TCommand, TResult>(Func<TCommand, Result<TResult>> handler)
        where TCommand : ICommand<TResult>
        => _commands[typeof(TCommand)] = command => handler((TCommand)command);

    public List<object> Commands { get; } = [];

    public Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default)
    {
        Commands.Add(command);
        return _commands.TryGetValue(command.GetType(), out var handler)
            ? Task.FromResult((Result<TResult>)handler(command))
            : throw new NotSupportedException($"No fake handler for {command.GetType().Name}.");
    }
}

internal sealed class FakeLicenseState(LicenseSnapshot initial) : ILicenseState
{
    public LicenseSnapshot Current { get; private set; } = initial;

    public event EventHandler<LicenseSnapshot>? Changed;

    public void Set(LicenseSnapshot snapshot)
    {
        Current = snapshot;
        Changed?.Invoke(this, snapshot);
    }

    public static LicenseSnapshot Snapshot(
        LicenseMode mode,
        LicenseReason reason = LicenseReason.None,
        DateTimeOffset? expiresAt = null,
        DateTimeOffset? graceEndsAt = null,
        int? daysRemaining = null)
        => new(mode, reason, "L-1", "Customer", "Business", "Standard", expiresAt, graceEndsAt, daysRemaining, "device", false, false, DateTimeOffset.UnixEpoch);
}

internal sealed class FakeAppLifetime : IAppLifetime
{
    public List<int> ShutdownCodes { get; } = [];

    public void Shutdown(int exitCode) => ShutdownCodes.Add(exitCode);
}

/// <summary>A minimal container: factories by service type (no concrete DI package in the test project).</summary>
internal sealed class TestServiceProvider : IServiceProvider
{
    private readonly Dictionary<Type, Func<object>> _factories = [];

    public TestServiceProvider Add<T>(Func<T> factory)
        where T : class
    {
        _factories[typeof(T)] = factory;
        return this;
    }

    public object? GetService(Type serviceType) => _factories.TryGetValue(serviceType, out var factory) ? factory() : null;
}

internal static class TestTime
{
    /// <summary>2026-10-10 12:00 UTC, local time zone UTC.</summary>
    public static FakeTimeProvider Create()
    {
        var provider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero));
        provider.SetLocalTimeZone(TimeZoneInfo.Utc);
        return provider;
    }
}

internal static class TestLog
{
    public static NullLogger<T> For<T>() => NullLogger<T>.Instance;
}
