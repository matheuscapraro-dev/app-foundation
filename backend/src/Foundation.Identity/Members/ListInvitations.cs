using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>Convites ainda não aceitos nem cancelados (inclusive os vencidos, que dá para reenviar).</summary>
public static class ListInvitations
{
    public sealed record Query : IQuery<Result<IReadOnlyList<InvitationResponse>>>;

    public sealed class Handler(IIdentityDbContext db, TimeProvider timeProvider)
        : IQueryHandler<Query, Result<IReadOnlyList<InvitationResponse>>>
    {
        public async ValueTask<Result<IReadOnlyList<InvitationResponse>>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = timeProvider.GetUtcNow();
            var invitations = await (
                from invitation in db.Invitations.AsNoTracking()
                join inviter in db.Users.AsNoTracking() on invitation.InvitedByUserId equals inviter.Id
                where invitation.Status == InvitationStatus.Pending
                orderby invitation.CreatedAt descending
                select new InvitationResponse(
                    invitation.Id,
                    invitation.Email,
                    invitation.Role,
                    inviter.Name,
                    invitation.CreatedAt,
                    invitation.ExpiresAt,
                    invitation.ExpiresAt <= now))
                .ToListAsync(cancellationToken);

            return invitations;
        }
    }
}
