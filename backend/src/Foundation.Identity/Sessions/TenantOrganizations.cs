using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;

namespace Foundation.Identity;

/// <summary>
/// <see cref="ITenantOrganizations"/> pela tabela <c>tenants</c>. A ligação, feita, não muda: as respostas
/// encontradas ficam guardadas no processo (as nulas não, para valer assim que o dono entrar).
/// </summary>
internal sealed class TenantOrganizations(IIdentityDbContext db, TenantOrganizationCache cache) : ITenantOrganizations
{
    public async ValueTask<string?> OrganizationOfAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (cache.Organizations.TryGetValue(tenantId, out var known))
        {
            return known;
        }

        var organizationId = await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.Id == tenantId)
            .Select(tenant => tenant.OrganizationId)
            .FirstOrDefaultAsync(cancellationToken);
        if (organizationId is not null)
        {
            cache.Remember(tenantId, organizationId);
        }

        return organizationId;
    }

    public async ValueTask<Guid?> TenantOfAsync(string organizationId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(organizationId);
        if (cache.Tenants.TryGetValue(organizationId, out var known))
        {
            return known;
        }

        var tenantId = await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.OrganizationId == organizationId)
            .Select(tenant => (Guid?)tenant.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (tenantId is { } found)
        {
            cache.Remember(found, organizationId);
        }

        return tenantId;
    }
}

/// <summary>O que já se sabe da ligação empresa ↔ organização, no processo.</summary>
internal sealed class TenantOrganizationCache
{
    public ConcurrentDictionary<Guid, string> Organizations { get; } = new();

    public ConcurrentDictionary<string, Guid> Tenants { get; } = new(StringComparer.Ordinal);

    public void Remember(Guid tenantId, string organizationId)
    {
        Organizations[tenantId] = organizationId;
        Tenants[organizationId] = tenantId;
    }
}
