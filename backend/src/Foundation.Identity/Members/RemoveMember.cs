using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>Tira alguém da equipe. As sessões dela nesta empresa são encerradas na hora.</summary>
public static class RemoveMember
{
    public sealed record Command(Guid UserId) : ICommand<Result>;

    public sealed class Handler(
        IIdentityDbContext db,
        ISessionUser currentUser,
        SessionManager sessions,
        SecurityLog securityLog,
        IEnumerable<IMemberRemovalHook> hooks)
        : ICommandHandler<Command, Result>
    {
        [Obsolete("Use o construtor com os ganchos de remoção (IMemberRemovalHook).")]
        public Handler(IIdentityDbContext db, ISessionUser currentUser, SessionManager sessions, SecurityLog securityLog)
            : this(db, currentUser, sessions, securityLog, [])
        {
        }

        public async ValueTask<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (currentUser is not { UserId: { } actorId, Role: { } actorRole, TenantId: { } tenantId })
            {
                return AuthErrors.NotAuthenticated;
            }

            var membership = await db.Memberships.FirstOrDefaultAsync(candidate => candidate.UserId == command.UserId, cancellationToken);
            if (membership is null)
            {
                return MemberErrors.NotFound;
            }

            var owners = await db.Memberships.CountAsync(candidate => candidate.Role == Role.Owner, cancellationToken);
            var allowed = membership.CanBeRemovedBy(actorId, actorRole, owners);
            if (allowed.IsFailure)
            {
                return allowed;
            }

            // O que o app desfaz quando alguém sai (ex.: o que estava em nome da pessoa), na mesma gravação.
            foreach (var hook in hooks)
            {
                await hook.OnRemovingAsync(command.UserId, actorId, cancellationToken);
            }

            db.Memberships.Remove(membership);
            var removed = await db.Users.FindAsync([command.UserId], cancellationToken);
            removed?.RequestAccessReview();
            securityLog.Record(SecurityEventTypes.MemberRemoved, command.UserId, tenantId);
            await db.SaveChangesAsync(cancellationToken);
            await sessions.RevokeAllAsync(command.UserId, exceptSessionId: null, cancellationToken, tenantId);
            return Result.Success();
        }
    }
}
