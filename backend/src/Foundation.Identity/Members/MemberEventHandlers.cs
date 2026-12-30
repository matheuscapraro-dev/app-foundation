using Microsoft.EntityFrameworkCore;
using Foundation.Application;

namespace Foundation.Identity;

/// <summary>
/// Manda o e-mail do convite, com o link gerado aqui (ver <c>IdentityEventHandlers.cs</c>). O evento
/// de um envio que já foi substituído por um reenvio é ignorado.
/// </summary>
internal sealed class InvitationEmailSender(
    IIdentityDbContext db,
    IInvitationMailer mailer,
    TimeProvider timeProvider) : IDomainEventHandler<InvitationSent>
{
    public async Task Handle(InvitationSent domainEvent, CancellationToken cancellationToken)
    {
        var invitation = await db.Invitations.FirstOrDefaultAsync(candidate => candidate.Id == domainEvent.InvitationId, cancellationToken);
        if (invitation is null)
        {
            return;
        }

        var rawToken = SecretToken.Generate();
        if (!invitation.TryIssue(domainEvent.SendId, SecretToken.Hash(rawToken)))
        {
            return;
        }

        await db.SaveChangesAsync(cancellationToken);

        var companyName = await db.Tenants.Where(tenant => tenant.Id == invitation.TenantId).Select(tenant => tenant.Name).FirstAsync(cancellationToken);
        var inviterName = await db.Users.Where(user => user.Id == invitation.InvitedByUserId).Select(user => user.Name).FirstOrDefaultAsync(cancellationToken);

        await mailer.SendAsync(new InvitationEmail(invitation.Email, inviterName ?? companyName, companyName, rawToken), cancellationToken);
        invitation.MarkSent(timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }
}
