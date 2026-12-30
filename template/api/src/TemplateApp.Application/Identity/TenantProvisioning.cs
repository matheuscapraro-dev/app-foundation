using TemplateApp.Application.Abstractions;
using TemplateApp.Domain.Tenancy;
using Foundation.Identity;

namespace TemplateApp.Application.Identity;

/// <summary>Como uma empresa nasce no app. O que toda empresa nova precisa ter pronto entra aqui.</summary>
internal sealed class TenantProvisioning(IAppDbContext db) : ITenantProvisioner
{
    /// <summary>Só adiciona ao contexto; quem chama grava (o dono entra pela plataforma).</summary>
    public TenantBase Provision(string name)
    {
        var tenant = Tenant.Create(name);
        db.Tenants.Add(tenant);
        return tenant;
    }
}
