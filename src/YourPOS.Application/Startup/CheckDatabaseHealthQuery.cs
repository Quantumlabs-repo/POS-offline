using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Startup;

/// <summary>
/// The startup database check (DATABASE.md §14, ARCHITECTURE §11.1) as a use case, so the startup screen and the
/// "database unavailable" recovery loop reach it through <see cref="IDispatcher"/> like every other ViewModel
/// dependency (P3-D4). Anonymous: it runs before any user exists and returns only categories, never connection
/// details. A read-only query: it is never license-gated (ARCHITECTURE §9.2).
/// </summary>
[AllowAnonymous]
public sealed record CheckDatabaseHealthQuery : IQuery<DatabaseHealthReport>;

/// <summary>Always succeeds: an unreachable or misconfigured database is reported inside the <see cref="DatabaseHealthReport"/>.</summary>
public sealed class CheckDatabaseHealthQueryHandler(IDatabaseHealthCheck healthCheck)
    : IQueryHandler<CheckDatabaseHealthQuery, DatabaseHealthReport>
{
    public async Task<Result<DatabaseHealthReport>> HandleAsync(CheckDatabaseHealthQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Result.Success(await healthCheck.CheckAsync(ct).ConfigureAwait(false));
    }
}
