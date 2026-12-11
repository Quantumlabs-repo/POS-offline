using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>The signed-in session (shell, lock screen) read from the in-memory session context.</summary>
internal sealed class GetCurrentSessionHandler(UserSessionContext session) : IQueryHandler<GetCurrentSessionQuery, CurrentSessionInfo>
{
    public Task<Result<CurrentSessionInfo>> HandleAsync(GetCurrentSessionQuery query, CancellationToken ct)
    {
        if (session.Session is not { } current)
        {
            return Task.FromResult(Result<CurrentSessionInfo>.Failure(Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated)));
        }

        return Task.FromResult(Result.Success(new CurrentSessionInfo(
            current.SessionId,
            current.UserId,
            current.Username,
            current.DisplayName,
            current.RoleId,
            current.Permissions,
            current.AuthenticatedAtUtc,
            session.IsLocked,
            session.MustChangePassword,
            session.PreferredLanguage)));
    }
}
