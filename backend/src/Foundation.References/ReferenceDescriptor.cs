using Foundation.Domain;

namespace Foundation.References;

/// <summary>Como um registro aparece em outro app: o que ele mostra no chip, no cartão e no link.</summary>
/// <param name="Title">Como o registro se chama na tela do app dono.</param>
/// <param name="Subtitle">Uma linha de contexto (a empresa da oportunidade).</param>
/// <param name="Status">A situação como o app mostra ("Proposta").</param>
/// <param name="Url">O caminho no app, relativo ao endereço dele (<c>/deals/0192...</c>).</param>
public sealed record ReferenceView(string Title, string? Subtitle, string? Status, string Url);

/// <summary>Um tipo de registro que outros apps podem citar. Registre com <c>AddFoundationReferences().Describe&lt;T&gt;()</c>.</summary>
public interface IReferenceDescriptor
{
    /// <summary>A entidade descrita (um agregado do app, dono de empresa).</summary>
    Type EntityType { get; }

    /// <summary>O tipo na referência (<c>deal</c>): minúsculas, números e hífen.</summary>
    string Type { get; }

    ValueTask<ReferenceView> DescribeAsync(object entity, CancellationToken cancellationToken);

    /// <summary>O registro saiu de cena sem ser apagado da tabela (exclusão lógica).</summary>
    bool IsGone(object entity);
}

/// <summary>Base dos descritores: o app diz o tipo e como mostrar.</summary>
/// <example>
/// <code>
/// public sealed class DealReference : ReferenceDescriptor&lt;Deal&gt;
/// {
///     public override string Type =&gt; "deal";
///     public override ValueTask&lt;ReferenceView&gt; DescribeAsync(Deal deal, CancellationToken ct) =&gt;
///         ValueTask.FromResult(new ReferenceView(deal.Title, null, null, $"/deals/{deal.Id}"));
/// }
/// </code>
/// </example>
public abstract class ReferenceDescriptor<TEntity> : IReferenceDescriptor
    where TEntity : AggregateRoot, ITenantOwned
{
    public Type EntityType => typeof(TEntity);

    public abstract string Type { get; }

    public abstract ValueTask<ReferenceView> DescribeAsync(TEntity entity, CancellationToken cancellationToken);

    /// <inheritdoc cref="IReferenceDescriptor.IsGone"/>
    public virtual bool IsGone(TEntity entity) => false;

    ValueTask<ReferenceView> IReferenceDescriptor.DescribeAsync(object entity, CancellationToken cancellationToken) =>
        DescribeAsync((TEntity)entity, cancellationToken);

    bool IReferenceDescriptor.IsGone(object entity) => IsGone((TEntity)entity);
}
