using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Audit;

internal enum PropertyRule
{
    Audit,
    Mask,
    Skip,

    /// <summary>Valor composto aberto: cada parte que mudou vira um campo.</summary>
    Unfold,
}

/// <summary>O que entra na trilha, decidido uma vez por entidade e por campo do modelo.</summary>
public sealed class AuditModel(IOptions<AuditOptions> options)
{
    private static readonly HashSet<string> Stamps =
        [nameof(IAuditable.CreatedAt), nameof(IAuditable.CreatedBy), nameof(IAuditable.UpdatedAt), nameof(IAuditable.UpdatedBy)];

    // Excluir e restaurar viram a operação da linha, não um campo mudado.
    private static readonly HashSet<string> Deletion = [nameof(ISoftDeletable.DeletedAt), nameof(ISoftDeletable.DeletedBy)];

    private readonly ConcurrentDictionary<IEntityType, bool> _audited = new();
    private readonly ConcurrentDictionary<(IProperty, IEntityType), PropertyRule> _rules = new();
    private readonly ConcurrentDictionary<IEntityType, IProperty?> _labels = new();

    private readonly ConcurrentDictionary<IModel, Dictionary<string, IEntityType>> _byName = new();
    private readonly ConcurrentDictionary<IProperty, IEntityType?> _references = new();

    private static readonly string[] LabelNames = ["Title", "Name", "FileName"];

    /// <summary>O nome estável do tipo na trilha.</summary>
    public string NameOf(Type entityType) => options.Value.NameOf(entityType);

    internal bool IsAudited(IEntityType entityType) => _audited.GetOrAdd(entityType, type =>
        !type.IsOwned()
        && !type.HasSharedClrType
        && type.FindPrimaryKey() is not null
        && !type.ClrType.IsDefined(typeof(NotAuditedAttribute), inherit: true)
        && !options.Value.IsIgnored(type.ClrType));

    /// <summary>
    /// O campo que dá nome ao registro: o que o app apontou ou, por convenção, <c>Title</c> ou <c>Name</c>. Campo
    /// protegido ou fora da trilha nunca vira nome.
    /// </summary>
    internal IProperty? LabelOf(IEntityType entityType) => _labels.GetOrAdd(entityType, type =>
    {
        var chosen = options.Value.RulesFor(type.ClrType)?.LabelProperty;
        var names = chosen is null ? LabelNames : [chosen];
        return names
            .Select(type.FindProperty)
            .FirstOrDefault(property => property is not null
                && property.ClrType == typeof(string)
                && (RuleOf(property, type) == PropertyRule.Audit || (chosen is not null && IsReadableKey(property, type))));
    });

    /// <summary>
    /// Uma chave que é um nome (o segredo <c>token</c> de uma conexão): não entra como campo mudado, porque a linha já a
    /// tem no id, mas serve de nome quando o app a aponta.
    /// </summary>
    private bool IsReadableKey(IProperty property, IEntityType type) =>
        property.IsPrimaryKey() && !options.Value.IsMaskedName(property.Name)
        && options.Value.RulesFor(type.ClrType) is { } rules && !rules.Ignored.Contains(property.Name) && !rules.Masked.Contains(property.Name);

    /// <summary>Como um campo aberto se abre: os objetos sempre; as listas, só quando o app disse o que dá nome aos itens.</summary>
    internal Unfolding UnfoldingOf(IProperty property, IEntityType entityType) =>
        options.Value.RulesFor(entityType.ClrType)?.Unfolded.GetValueOrDefault(property.Name) is { } itemName
            ? new Unfolding([itemName])
            : Unfolding.Objects;

    /// <summary>A entidade do modelo que a trilha chama por este nome; nulo quando o nome não é deste modelo.</summary>
    internal IEntityType? EntityOf(IModel model, string name) => _byName
        .GetOrAdd(model, source => source.GetEntityTypes()
            .Where(type => !type.IsOwned() && !type.HasSharedClrType && type.FindPrimaryKey() is not null)
            .GroupBy(type => NameOf(type.ClrType), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal))
        .GetValueOrDefault(name);

    /// <summary>
    /// A referência que dá nome ao registro: a que o app apontou (<c>LabelFrom</c>) ou, na linha que só liga dois
    /// registros (a etiqueta posta no pedido), a que não é a raiz.
    /// </summary>
    internal string? LabelReferenceOf(IEntityType entityType) =>
        options.Value.RulesFor(entityType.ClrType)?.LabelReference
        ?? (LabelOf(entityType) is null && entityType.FindPrimaryKey()?.Properties.Where(key => IsJoinReference(key, entityType)).ToList() is [{ } only] ? only.Name : null);

    /// <summary>
    /// A parte de uma chave composta que aponta outro registro com nome: é o que a linha de ligação tem a dizer.
    /// A empresa e a raiz ficam de fora, porque a trilha já as guarda.
    /// </summary>
    private bool IsJoinReference(IProperty property, IEntityType entityType) =>
        entityType.FindPrimaryKey() is { Properties.Count: > 1 } key
        && key.Properties.Contains(property)
        && property.Name != nameof(ITenantOwned.TenantId)
        && property.Name != options.Value.RulesFor(entityType.ClrType)?.RootKeyProperty
        && ReferenceOf(property) is not null;

    /// <summary>Os tipos listados na trilha deste, com o campo que aponta para ele (<c>ListedIn</c>).</summary>
    internal IEnumerable<(Type Child, string KeyProperty)> ListedIn(IEntityType parent) => options.Value.ListedIn(parent.ClrType);

    /// <summary>
    /// O registro que um campo aponta, pela chave estrangeira do modelo: só quando ele tem chave única de
    /// <see cref="Guid"/> e um campo que lhe dá nome. É o que troca o id pelo nome na leitura.
    /// </summary>
    internal IEntityType? ReferenceOf(IProperty property) => _references.GetOrAdd(property, field =>
        field.GetContainingForeignKeys()
            .Where(key => key.Properties.Count == 1 && !key.IsOwnership)
            .Select(key => key.PrincipalEntityType)
            .Concat(DeclaredReference(field) is { } declared ? [declared] : [])
            .FirstOrDefault(principal => KeyOf(principal) is not null && LabelOf(principal) is not null));

    /// <summary>O registro que o app disse que o campo aponta (<c>RefersTo</c>), quando o banco não tem a chave estrangeira.</summary>
    private IEntityType? DeclaredReference(IProperty field) =>
        field.DeclaringType is IEntityType owner
        && options.Value.RulesFor(owner.ClrType)?.References.GetValueOrDefault(field.Name) is { } target
            ? owner.Model.FindEntityType(target)
            : null;

    /// <summary>Os campos que descrevem o registro ao lado do nome (<c>Facts</c>), só os que a trilha pode mostrar.</summary>
    internal IReadOnlyList<IProperty> FactsOf(IEntityType entityType) =>
        [.. (options.Value.RulesFor(entityType.ClrType)?.Facts ?? [])
            .Select(entityType.FindProperty)
            .OfType<IProperty>()
            .Where(property => RuleOf(property, entityType) == PropertyRule.Audit)];

    /// <summary>A chave do registro, quando é uma só e de <see cref="Guid"/>.</summary>
    internal static IProperty? KeyOf(IEntityType entityType) =>
        entityType.FindPrimaryKey() is { Properties: [{ } key] } && key.ClrType == typeof(Guid) ? key : null;

    internal PropertyRule RuleOf(IProperty property, IEntityType entityType) => _rules.GetOrAdd((property, entityType), key =>
    {
        var (field, entity) = key;
        var settings = options.Value;
        var rules = settings.RulesFor(entity.ClrType);
        var name = field.Name;

        if ((field.IsPrimaryKey() && !IsJoinReference(field, entity))
            || field.IsConcurrencyToken
            || (name == nameof(ITenantOwned.TenantId) && typeof(ITenantOwned).IsAssignableFrom(entity.ClrType))
            || (Stamps.Contains(name) && typeof(IAuditable).IsAssignableFrom(entity.ClrType))
            || (Deletion.Contains(name) && typeof(ISoftDeletable).IsAssignableFrom(entity.ClrType))
            || (entity.FindOwnership() is { } ownership && ownership.Properties.Contains(field))
            || rules?.Ignored.Contains(name) == true
            || field.PropertyInfo?.IsDefined(typeof(NotAuditedAttribute), inherit: true) == true)
        {
            return PropertyRule.Skip;
        }

        return rules?.Masked.Contains(name) == true
            || field.PropertyInfo?.IsDefined(typeof(AuditMaskedAttribute), inherit: true) == true
            || settings.IsMaskedName(name)
            ? PropertyRule.Mask
            : rules?.Unfolded.ContainsKey(name) == true ? PropertyRule.Unfold : PropertyRule.Audit;
    });
}
