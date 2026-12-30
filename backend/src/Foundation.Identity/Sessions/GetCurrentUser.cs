using Mediator;
using Foundation.Domain;

namespace Foundation.Identity;

public static class GetCurrentUser
{
    public sealed record Query : IQuery<Result<CurrentUserResponse>>;

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, IRealtimeCursor realtime, IRolePermissions permissions)
        : IQueryHandler<Query, Result<CurrentUserResponse>>
    {
        public async ValueTask<Result<CurrentUserResponse>> Handle(Query query, CancellationToken cancellationToken) =>
            currentUser is { UserId: { } userId, TenantId: { } tenantId }
                ? await db.LoadCurrentUserAsync(realtime, permissions, userId, tenantId, cancellationToken)
                : AuthErrors.NotAuthenticated;
    }
}
