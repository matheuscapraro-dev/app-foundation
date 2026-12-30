using Foundation.Identity;

namespace TemplateApp.Domain.Tenancy;

/// <summary>
/// A empresa cliente. O nome e a autoria vêm da plataforma (<see cref="TenantBase"/>); aqui entra o que
/// for só deste app.
/// </summary>
public sealed class Tenant : TenantBase
{
    private Tenant()
    {
    }

    private Tenant(string name) : base(name)
    {
    }

    public static Tenant Create(string name) => new(name);
}
