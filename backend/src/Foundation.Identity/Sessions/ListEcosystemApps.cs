using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Identity;

/// <param name="Apps">Os apps que a pessoa pode abrir, na ordem do ecossistema, com este marcado.</param>
public sealed record EcosystemAppsResponse(IReadOnlyList<EcosystemApp> Apps);

/// <summary>
/// Os apps do ecossistema que a pessoa logada pode abrir, para o menu de troca de app. Quem nunca
/// entrou pelo provedor de identidade (sem <c>sub</c>) e o app sem <see cref="IEcosystemApps"/> recebem a lista vazia.
/// </summary>
public static class ListEcosystemApps
{
    public sealed record Query : IQuery<Result<EcosystemAppsResponse>>;

    public sealed class Handler(
        IIdentityDbContext db,
        ISessionUser currentUser,
        IEcosystemApps apps,
        IOptions<AuthOptions> options) : IQueryHandler<Query, Result<EcosystemAppsResponse>>
    {
        public async ValueTask<Result<EcosystemAppsResponse>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not { } userId)
            {
                return AuthErrors.NotAuthenticated;
            }

            var provider = options.Value.CentralProvider;
            var subject = await db.Users.AsNoTracking()
                .Where(user => user.Id == userId)
                .SelectMany(user => user.ExternalIdentities)
                .Where(identity => identity.Provider == provider)
                .Select(identity => identity.Subject)
                .FirstOrDefaultAsync(cancellationToken);

            return new EcosystemAppsResponse(subject is null ? [] : await apps.ListForAsync(subject, cancellationToken));
        }
    }
}
