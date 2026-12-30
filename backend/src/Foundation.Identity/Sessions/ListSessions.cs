using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>As sessões abertas da pessoa logada, em todas as empresas dela, da mais recente para a mais antiga.</summary>
public static class ListSessions
{
    public sealed record Query : IQuery<Result<IReadOnlyList<SessionResponse>>>;

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, TimeProvider timeProvider)
        : IQueryHandler<Query, Result<IReadOnlyList<SessionResponse>>>
    {
        public async ValueTask<Result<IReadOnlyList<SessionResponse>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not { } userId)
            {
                return AuthErrors.NotAuthenticated;
            }

            var now = timeProvider.GetUtcNow();
            var currentSessionId = currentUser.SessionId;
            var sessions = await (
                from session in db.Sessions.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on session.TenantId equals tenant.Id
                where session.UserId == userId && session.RevokedAt == null && session.ExpiresAt > now
                orderby session.LastSeenAt descending
                select new SessionResponse(
                    session.Id,
                    session.AuthMethod,
                    tenant.Name,
                    session.IpAddress,
                    session.UserAgent,
                    session.CreatedAt,
                    session.LastSeenAt,
                    session.Id == currentSessionId))
                .ToListAsync(cancellationToken);

            return sessions;
        }
    }
}
