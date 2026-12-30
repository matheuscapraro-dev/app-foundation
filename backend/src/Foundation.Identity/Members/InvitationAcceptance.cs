using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Achar um convite pelo link e aceitá-lo, venha a pessoa por senha, por provedor externo ou já
/// logada. O link é aberto por quem ainda não está na empresa, então a busca ignora o filtro de
/// empresa: só o hash do token, que só a pessoa convidada tem, identifica o convite.
/// </summary>
public sealed class InvitationAcceptance(IIdentityDbContext db, SecurityLog securityLog, TimeProvider timeProvider)
{
    public async Task<Invitation?> FindAcceptableAsync(string rawToken, CancellationToken cancellationToken)
    {
        var hash = SecretToken.Hash(rawToken);
        var invitation = await db.Invitations
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .FirstOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);

        return invitation is not null && invitation.IsAcceptable(timeProvider.GetUtcNow()) ? invitation : null;
    }

    /// <summary>
    /// Convites ainda aceitáveis para o e-mail, do mais novo para o mais antigo. Serve a quem entra
    /// no app sem o link: o e-mail confirmado pelo provedor vale como o link (que só chega a esse
    /// e-mail).
    /// </summary>
    public async Task<IReadOnlyList<Invitation>> FindAcceptableForEmailAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = User.NormalizeEmail(email);
        var now = timeProvider.GetUtcNow();
        var invitations = await db.Invitations
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .Where(candidate => candidate.Email == normalized
                && candidate.Status == InvitationStatus.Pending
                && candidate.TokenHash != null
                && candidate.ExpiresAt > now)
            .OrderByDescending(candidate => candidate.CreatedAt)
            .ToListAsync(cancellationToken);

        return invitations;
    }

    /// <summary>Marca o convite como aceito e cria o vínculo (se a pessoa ainda não for da empresa).</summary>
    public async Task<Result> AcceptAsync(Invitation invitation, User user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!string.Equals(user.Email, invitation.Email, StringComparison.Ordinal))
        {
            return MemberErrors.InvitationEmailMismatch;
        }

        var accepted = invitation.Accept(user.Id, now);
        if (accepted.IsFailure)
        {
            return accepted;
        }

        var alreadyMember = await db.Memberships
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .AnyAsync(membership => membership.TenantId == invitation.TenantId && membership.UserId == user.Id, cancellationToken);
        if (!alreadyMember)
        {
            db.Memberships.Add(Membership.Create(invitation.TenantId, user.Id, invitation.Role));
        }

        securityLog.Record(SecurityEventTypes.InvitationAccepted, user.Id, invitation.TenantId, invitation.Email);
        return Result.Success();
    }
}
