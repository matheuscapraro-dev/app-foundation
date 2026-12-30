namespace Foundation.Application;

/// <summary>
/// As exceções à exclusão lógica dentro de uma unidade de trabalho. Remover do contexto um registro com
/// exclusão lógica só o marca como excluído; quando a linha precisa sair de verdade (o registro que foi
/// juntado em outro, o apagamento pedido pelo titular do dado), o caso de uso diz antes, registro a registro.
/// </summary>
public sealed class SoftDeleteScope
{
    private readonly HashSet<object> _purged = new(ReferenceEqualityComparer.Instance);

    /// <summary>Este registro sai do banco de verdade quando for removido do contexto.</summary>
    public void Purge(object entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _purged.Add(entity);
    }

    /// <inheritdoc cref="Purge(object)"/>
    public void Purge(IEnumerable<object> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        foreach (var entity in entities)
        {
            Purge(entity);
        }
    }

    public bool IsPurged(object entity) => _purged.Contains(entity);
}
