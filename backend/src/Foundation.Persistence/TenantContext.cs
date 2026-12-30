using Foundation.Application;

namespace Foundation.Persistence;

/// <summary>A empresa do escopo (requisição, mensagem, job). Registrado por escopo.</summary>
public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }

    public void Set(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("O identificador da empresa não pode ser vazio.", nameof(tenantId));
        }

        if (TenantId is { } current && current != tenantId)
        {
            throw new InvalidOperationException("O escopo atual já pertence a outra empresa.");
        }

        TenantId = tenantId;
    }
}
