namespace Foundation.Domain;

/// <summary>
/// Dado que pertence a uma empresa (tenant). O DbContext filtra toda consulta por tenant e
/// preenche/valida o <see cref="TenantId"/> ao salvar; o código de negócio não precisa setar.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
