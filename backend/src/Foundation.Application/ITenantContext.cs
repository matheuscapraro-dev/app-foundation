namespace Foundation.Application;

/// <summary>
/// Empresa em nome da qual o escopo atual está rodando. Em requisições HTTP vem da sessão; em
/// processamento em segundo plano (outbox, jobs) é definida explicitamente por mensagem.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    /// <summary>Define a empresa do escopo. Trocar de empresa no mesmo escopo é erro de programação.</summary>
    void Set(Guid tenantId);
}
