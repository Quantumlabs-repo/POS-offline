using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Users;

/// <summary>The roles with their permission codes (role picker, role editor).</summary>
internal sealed class ListRolesHandler(IIdentityQueries queries) : IQueryHandler<ListRolesQuery, IReadOnlyList<RoleSummary>>
{
    public async Task<Result<IReadOnlyList<RoleSummary>>> HandleAsync(ListRolesQuery query, CancellationToken ct)
        => Result.Success(await queries.ListRolesAsync(ct).ConfigureAwait(false));
}
