namespace Foundation.Application;

/// <summary>
/// Quem está logado e em qual empresa, no mínimo que a camada web precisa para montar o escopo da
/// requisição (empresa do filtro, marcas nos logs e traces, limites por pessoa). O "usuário atual" do
/// app (papel, sessão) estende este contrato.
/// </summary>
public interface IUserContext : ICurrentActor
{
    bool IsAuthenticated { get; }

    /// <summary>A empresa da sessão; nula sem login ou antes de escolher uma.</summary>
    Guid? TenantId { get; }
}
