using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// A empresa cliente, no que todo app precisa dela: o nome e a autoria. O app tem a dele herdando
/// desta (e acrescenta o que for só dele); a tabela é <c>tenants</c>. Nasce pelo
/// <c>ITenantProvisioner</c> do app, que sabe o que mais uma empresa nova precisa ter.
/// </summary>
public abstract class TenantBase : AggregateRoot, IAuditable
{
    public const int MaxNameLength = 200;

    public const int MaxOrganizationIdLength = 64;

    protected TenantBase()
    {
    }

    protected TenantBase(string name) => Name = name.Trim();

    public string Name { get; private set; } = null!;

    /// <summary>
    /// A organização desta empresa no provedor de identidade: o id que todos os apps usam para falar da mesma
    /// empresa (o <see cref="AggregateRoot"/> Id é só deste app). Nula até a ligação; uma
    /// organização tem no máximo uma empresa em cada app.
    /// </summary>
    public string? OrganizationId { get; private set; }

    /// <summary>
    /// Liga a empresa à organização uma vez só; depois disso não muda. Levanta
    /// <see cref="TenantOrganizationLinked"/>.
    /// </summary>
    /// <returns>Se ligou agora.</returns>
    public bool LinkOrganization(string organizationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(organizationId);
        if (OrganizationId is not null)
        {
            return false;
        }

        OrganizationId = organizationId.Trim();
        Raise(new TenantOrganizationLinked(Id, OrganizationId));
        return true;
    }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }
}
