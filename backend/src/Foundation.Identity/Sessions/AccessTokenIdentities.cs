using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>Quem um token do provedor de identidade representa aqui: a pessoa, a empresa e o papel dela nessa empresa.</summary>
public sealed record AccessTokenIdentity(Guid UserId, Guid TenantId, Role Role);

/// <summary>
/// Traduz a pessoa de um token do provedor de identidade (agentes e o Assistente, pelo MCP) em conta, empresa e papel
/// do app. As mesmas regras da sessão: conta ativa e vínculo com a empresa, lidos do banco com cache
/// curto, então tirar alguém da empresa vale em segundos, sem precisar revogar token.
/// </summary>
public sealed class AccessTokenIdentityResolver(IIdentityDbContext db, IMemoryCache cache, IOptions<AuthOptions> options)
{
    private readonly TimeSpan _cacheDuration = options.Value.Session.CacheDuration;

    /// <param name="provider">A chave do provedor em <c>Auth:Providers</c> (o provedor de identidade).</param>
    /// <param name="subject">O <c>sub</c> do token.</param>
    /// <param name="tenantId">A empresa pedida; sem ela, vale a única empresa da pessoa.</param>
    public async Task<Result<AccessTokenIdentity>> ResolveAsync(
        string provider,
        string subject,
        Guid? tenantId,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"access-token:{provider}:{subject}:{tenantId}";
        if (cache.TryGetValue(cacheKey, out AccessTokenIdentity? cached) && cached is not null)
        {
            return cached;
        }

        var memberships = await (
            from user in db.Users.AsNoTracking()
            join membership in db.Memberships.AsNoTracking() on user.Id equals membership.UserId
            where user.IsActive
                && user.ExternalIdentities.Any(identity => identity.Provider == provider && identity.Subject == subject)
            select new AccessTokenIdentity(user.Id, membership.TenantId, membership.Role))
            // A empresa ainda não é conhecida: é justamente o que se está descobrindo.
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .Take(50)
            .ToListAsync(cancellationToken);

        var resolved = Choose(memberships, tenantId);
        if (resolved.IsSuccess)
        {
            cache.Set(cacheKey, resolved.Value, _cacheDuration);
        }

        return resolved;
    }

    private static Result<AccessTokenIdentity> Choose(List<AccessTokenIdentity> memberships, Guid? tenantId)
    {
        if (memberships.Count == 0)
        {
            return AuthErrors.NoMembership;
        }

        if (tenantId is { } requested)
        {
            var match = memberships.Find(membership => membership.TenantId == requested);
            return match is null ? AuthErrors.TenantUnavailable : match;
        }

        return memberships.Count == 1 ? memberships[0] : AuthErrors.TenantRequired;
    }
}
