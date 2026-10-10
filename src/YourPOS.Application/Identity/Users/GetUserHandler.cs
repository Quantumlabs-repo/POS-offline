using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Users;

/// <summary>One user for the edit form; <see cref="IdentityErrorCodes.UserNotFound"/> (NotFound) when unknown.</summary>
internal sealed class GetUserHandler(IIdentityQueries queries) : IQueryHandler<GetUserQuery, UserSummary>
{
    public async Task<Result<UserSummary>> HandleAsync(GetUserQuery query, CancellationToken ct)
        => await queries.GetUserAsync(query.UserId, ct).ConfigureAwait(false) is { } user
            ? Result.Success(user)
            : UserManagementSupport.UserNotFound();
}
