using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Identity;

public sealed record TenantSummary(Guid Id, string Name);

/// <summary>Uma empresa de que a pessoa participa, para o seletor de empresa.</summary>
public sealed record MembershipSummary(Guid TenantId, string TenantName, Role Role);

/// <param name="Tenant">A empresa ativa nesta sessão.</param>
/// <param name="Memberships">Todas as empresas da pessoa, inclusive a ativa, por nome.</param>
/// <param name="EmailVerified">Sem e-mail confirmado, ações que falam com o mundo de fora ficam bloqueadas.</param>
/// <param name="StreamSeq">
/// Posição do stream de eventos da empresa no momento desta resposta. A tela abre o stream a partir
/// dela, antes de carregar qualquer outro dado, para não perder o que acontecer no meio do caminho.
/// </param>
public sealed record CurrentUserResponse(
    Guid Id,
    string Name,
    string Email,
    bool EmailVerified,
    Role Role,
    TenantSummary Tenant,
    IReadOnlyList<MembershipSummary> Memberships,
    IReadOnlyCollection<string> Permissions,
    long StreamSeq);

/// <summary>Resultado de login/cadastro. O token só existe para a API gravar o cookie; nunca vai no corpo.</summary>
public sealed record AuthSession(IssuedSession Session, CurrentUserResponse User);

internal static class CurrentUserQueries
{
    /// <summary>
    /// Monta o "quem sou eu" de uma pessoa numa empresa. Lê os vínculos de todas as empresas dela,
    /// por isso ignora o filtro de empresa (só os vínculos da própria pessoa entram).
    /// </summary>
    public static async Task<Result<CurrentUserResponse>> LoadCurrentUserAsync(
        this IIdentityDbContext db,
        IRealtimeCursor realtime,
        IRolePermissions permissions,
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new { candidate.Id, candidate.Name, candidate.Email, candidate.EmailVerifiedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return AuthErrors.NotAuthenticated;
        }

        var memberships = await (
            from membership in db.Memberships.AsNoTracking()
            join tenant in db.Tenants.AsNoTracking() on membership.TenantId equals tenant.Id
            where membership.UserId == userId
            orderby tenant.Name, tenant.Id
            select new MembershipSummary(tenant.Id, tenant.Name, membership.Role))
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .ToListAsync(cancellationToken);

        var active = memberships.FirstOrDefault(membership => membership.TenantId == tenantId);
        if (active is null)
        {
            return AuthErrors.TenantUnavailable;
        }

        var streamSeq = await realtime.GetLastSeqAsync(tenantId, cancellationToken);
        return new CurrentUserResponse(
            user.Id,
            user.Name,
            user.Email,
            user.EmailVerifiedAt is not null,
            active.Role,
            new TenantSummary(active.TenantId, active.TenantName),
            memberships,
            [.. permissions.For(active.Role).Order(StringComparer.Ordinal)],
            streamSeq);
    }
}
