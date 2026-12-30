namespace Foundation.Domain;

/// <summary>
/// Registro com exclusão lógica: excluir marca quando e quem, a linha fica no banco e some das consultas
/// (filtro <c>deleted</c>), e dá para restaurar. Os dois campos são preenchidos ao salvar, como os
/// carimbos de <see cref="IAuditable"/>: a entidade só os declara, com <c>private set</c>.
/// </summary>
public interface ISoftDeletable
{
    /// <summary>Quando foi excluído; nulo enquanto vale.</summary>
    DateTimeOffset? DeletedAt { get; }

    /// <summary>Quem excluiu; nulo quando foi o próprio app (trabalho de fundo).</summary>
    Guid? DeletedBy { get; }
}
