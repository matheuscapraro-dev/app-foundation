using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Cancela um convite: o link deixa de valer na hora. Segue as regras de papel de
/// <see cref="Membership.CanManage"/> (um Admin não mexe em convite para Owner).
/// </summary>
public static class RevokeInvitation
{
    public sealed record Command(Guid InvitationId) : ICommand<Result>;

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, SecurityLog securityLog)
        : ICommandHandler<Command, Result>
    {
        public async ValueTask<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            var invitation = await db.Invitations.FirstOrDefaultAsync(candidate => candidate.Id == command.InvitationId, cancellationToken);
            if (invitation is null)
            {
                return MemberErrors.InvitationNotFound;
            }

            if (currentUser.Role is not { } actorRole || !Membership.CanManage(actorRole, invitation.Role))
            {
                return MemberErrors.CannotManageRole;
            }

            var revoked = invitation.Revoke();
            if (revoked.IsFailure)
            {
                return revoked;
            }

            securityLog.Record(SecurityEventTypes.InvitationRevoked, currentUser.UserId, currentUser.TenantId, invitation.Email);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
    }
}
