using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Manda o convite de novo, com link novo e prazo renovado. O link anterior deixa de valer. Segue as
/// regras de papel de <see cref="Membership.CanManage"/>: reenviar revive o convite, então quem não
/// poderia convidar para aquele papel também não reenvia.
/// </summary>
public static class ResendInvitation
{
    public sealed record Command(Guid InvitationId) : ICommand<Result>;

    public sealed class Handler : ICommandHandler<Command, Result>
    {
        private readonly IIdentityDbContext db;
        private readonly ISessionUser? currentUser;
        private readonly SecurityLog? securityLog;
        private readonly TimeProvider timeProvider;

        public Handler(IIdentityDbContext db, ISessionUser currentUser, SecurityLog securityLog, TimeProvider timeProvider)
        {
            this.db = db;
            this.currentUser = currentUser;
            this.securityLog = securityLog;
            this.timeProvider = timeProvider;
        }

        /// <summary>Sem quem está pedindo não dá para conferir o papel: este construtor recusa todo reenvio.</summary>
        [Obsolete("Use o construtor com ISessionUser e SecurityLog: sem eles o reenvio é recusado.")]
        public Handler(IIdentityDbContext db, TimeProvider timeProvider)
        {
            this.db = db;
            this.timeProvider = timeProvider;
        }

        public async ValueTask<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (currentUser is not { UserId: { } actorId, Role: { } actorRole, TenantId: { } tenantId } || securityLog is null)
            {
                return AuthErrors.NotAuthenticated;
            }

            var invitation = await db.Invitations.FirstOrDefaultAsync(candidate => candidate.Id == command.InvitationId, cancellationToken);
            if (invitation is null)
            {
                return MemberErrors.InvitationNotFound;
            }

            if (!Membership.CanManage(actorRole, invitation.Role))
            {
                return MemberErrors.CannotManageRole;
            }

            var resent = invitation.Resend(timeProvider.GetUtcNow());
            if (resent.IsFailure)
            {
                return resent;
            }

            securityLog.Record(SecurityEventTypes.InvitationResent, actorId, tenantId, invitation.Email);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
    }
}
