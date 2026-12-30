using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>O que a tela do convite mostra a quem abriu o link (sem login).</summary>
public static class GetInvitation
{
    public sealed record Query(string Token) : IQuery<Result<InvitationPreviewResponse>>;

    internal sealed class Validator : AbstractValidator<Query>
    {
        public Validator() => RuleFor(query => query.Token).NotEmpty().MaximumLength(128).WithName("Link");
    }

    public sealed class Handler(IIdentityDbContext db, InvitationAcceptance invitations)
        : IQueryHandler<Query, Result<InvitationPreviewResponse>>
    {
        public async ValueTask<Result<InvitationPreviewResponse>> Handle(Query query, CancellationToken cancellationToken)
        {
            var invitation = await invitations.FindAcceptableAsync(query.Token, cancellationToken);
            if (invitation is null)
            {
                return MemberErrors.InvitationInvalid;
            }

            var companyName = await db.Tenants.AsNoTracking()
                .Where(tenant => tenant.Id == invitation.TenantId)
                .Select(tenant => tenant.Name)
                .FirstAsync(cancellationToken);
            var inviterName = await db.Users.AsNoTracking()
                .Where(user => user.Id == invitation.InvitedByUserId)
                .Select(user => user.Name)
                .FirstOrDefaultAsync(cancellationToken);
            var accountExists = await db.EmailInUseAsync(invitation.Email, cancellationToken);

            return new InvitationPreviewResponse(companyName, inviterName ?? companyName, invitation.Email, invitation.Role, accountExists);
        }
    }
}
