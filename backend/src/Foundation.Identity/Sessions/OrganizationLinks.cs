using Microsoft.EntityFrameworkCore;
using Foundation.Application;

namespace Foundation.Identity;

/// <summary>
/// Liga a empresa do app à organização do provedor de identidade, que é a mesma empresa em todos os apps. Quem
/// liga é o dono, ao entrar: a organização dele vem do provedor. Uma organização tem no máximo uma
/// empresa em cada app.
/// </summary>
internal static class OrganizationLinks
{
    public static Task<bool> OrganizationInUseAsync(this IIdentityDbContext db, string organizationId, CancellationToken cancellationToken) =>
        db.Tenants.AnyAsync(tenant => tenant.OrganizationId == organizationId, cancellationToken);

    /// <returns>Se ligou agora (quem chama grava).</returns>
    public static async Task<bool> TryLinkOrganizationAsync(
        this IIdentityDbContext db,
        Guid tenantId,
        Guid userId,
        string? organizationId,
        SecurityLog securityLog,
        CancellationToken cancellationToken)
    {
        if (organizationId is not { Length: > 0 })
        {
            return false;
        }

        var isOwner = await db.Memberships
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .AnyAsync(
                membership => membership.TenantId == tenantId && membership.UserId == userId && membership.Role == Role.Owner,
                cancellationToken);
        if (!isOwner || await db.OrganizationInUseAsync(organizationId, cancellationToken))
        {
            return false;
        }

        var tenant = await db.Tenants.FirstOrDefaultAsync(candidate => candidate.Id == tenantId, cancellationToken);
        if (tenant is null || !tenant.LinkOrganization(organizationId))
        {
            return false;
        }

        securityLog.Record(SecurityEventTypes.OrganizationLinked, userId, tenantId, organizationId);
        return true;
    }
}
