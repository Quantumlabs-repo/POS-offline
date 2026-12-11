using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Users;

/// <summary>The user list (no hashes; IIdentityQueries projection).</summary>
internal sealed class ListUsersHandler(IIdentityQueries queries) : IQueryHandler<ListUsersQuery, IReadOnlyList<UserSummary>>
{
    public async Task<Result<IReadOnlyList<UserSummary>>> HandleAsync(ListUsersQuery query, CancellationToken ct)
        => Result.Success(await queries.ListUsersAsync(query.IncludeInactive, ct).ConfigureAwait(false));
}
