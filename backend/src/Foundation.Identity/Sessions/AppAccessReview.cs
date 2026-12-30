using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Application;

namespace Foundation.Identity;

/// <summary>
/// Mantém o acesso ao app no provedor de identidade igual ao que vale aqui: quem tem conta ativa e está em pelo
/// menos uma empresa usa o app; o resto não. Roda no worker (pela outbox), a cada login e a cada
/// entrada ou saída de empresa, então um aviso perdido se corrige no próximo login. Quem nunca entrou
/// pelo provedor de identidade (sem <c>sub</c>) não tem o que registrar.
/// </summary>
internal sealed class AppAccessReview(
    IIdentityDbContext db,
    IAppAccessDirectory directory,
    IOptions<AuthOptions> options) : IDomainEventHandler<AccessReviewRequested>
{
    public async Task Handle(AccessReviewRequested domainEvent, CancellationToken cancellationToken)
    {
        var provider = options.Value.CentralProvider;
        var person = await db.Users.AsNoTracking()
            .Where(user => user.Id == domainEvent.UserId)
            .Select(user => new
            {
                user.IsActive,
                Subject = user.ExternalIdentities
                    .Where(identity => identity.Provider == provider)
                    .Select(identity => identity.Subject)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (person?.Subject is not { } subject)
        {
            return;
        }

        var hasAccess = person.IsActive && await db.Memberships
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .AnyAsync(membership => membership.UserId == domainEvent.UserId, cancellationToken);
        await directory.SetAccessAsync(subject, hasAccess, cancellationToken);
    }
}
