using System.Globalization;
using System.Text;
using Foundation.Domain;

namespace Foundation.Labels;

/// <summary>Quantas etiquetas de um grupo um registro pode ter. Persistido como texto; não renomear.</summary>
public enum LabelSelection
{
    /// <summary>Várias (ex.: categorias: material e transporte).</summary>
    Many = 0,

    /// <summary>Uma só: o grupo funciona como um "tipo" (ex.: segmento).</summary>
    One = 1,
}

/// <summary>
/// Um conjunto de etiquetas com regra: em que escopos do app vale (<see cref="Scopes"/>, como
/// <c>task</c> e <c>project</c>), se escolhe uma ou várias e se é obrigatório (o app decide quando
/// cobra: ao avançar, ao fechar). Só quem configura a empresa mexe em grupos.
/// </summary>
public sealed class LabelGroup : AggregateRoot, ITenantOwned, IAuditable
{
    public const int MaxNameLength = 60;

    private LabelGroup()
    {
    }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; } = null!;

    public LabelSelection Selection { get; private set; }

    /// <summary>Os escopos do app onde o grupo vale (pelo menos um).</summary>
    public IReadOnlyList<string> Scopes { get; private set; } = [];

    /// <summary>O registro precisa de uma etiqueta deste grupo nos momentos que o app cobra.</summary>
    public bool Required { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public static LabelGroup Create(string name, LabelSelection selection, IEnumerable<string> scopes, bool required)
    {
        var group = new LabelGroup();
        group.Apply(name, selection, scopes, required);
        group.Raise(new LabelCatalogChanged());
        return group;
    }

    /// <summary>
    /// Um grupo com que uma empresa nova já nasce. A empresa é informada aqui porque isto roda no
    /// cadastro, quando ainda não há empresa no escopo; sem evento, porque ninguém está olhando ainda.
    /// </summary>
    public static LabelGroup CreateForNewTenant(Guid tenantId, string name, LabelSelection selection, IEnumerable<string> scopes, bool required)
    {
        var group = new LabelGroup { TenantId = tenantId };
        group.Apply(name, selection, scopes, required);
        return group;
    }

    public void Update(string name, LabelSelection selection, IEnumerable<string> scopes, bool required)
    {
        var before = (Name, Selection, string.Join(',', Scopes), Required);
        Apply(name, selection, scopes, required);
        if (before != (Name, Selection, string.Join(',', Scopes), Required))
        {
            Raise(new LabelCatalogChanged());
        }
    }

    /// <summary>Avisa que o grupo vai sair (as etiquetas dele saem junto, pelo banco).</summary>
    public void MarkRemoved() => Raise(new LabelCatalogChanged());

    public bool AppliesTo(string scope) => Scopes.Contains(scope, StringComparer.Ordinal);

    private void Apply(string name, LabelSelection selection, IEnumerable<string> scopes, bool required)
    {
        var distinct = scopes.Select(scope => scope.Trim()).Where(scope => scope.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (distinct.Count == 0)
        {
            throw new ArgumentException("Um grupo vale em pelo menos um escopo; valide antes.", nameof(scopes));
        }

        Name = name.Trim();
        Selection = selection;
        Scopes = distinct;
        Required = required;
    }
}

/// <summary>
/// Uma etiqueta: nome e cor, solta (uma tag rápida que quem edita cria na hora) ou dentro de um grupo
/// (que dá a regra). O nome não repete no mesmo grupo, nem entre as soltas.
/// </summary>
public sealed class Label : AggregateRoot, ITenantOwned, IAuditable
{
    public const int MaxNameLength = 40;

    private Label()
    {
    }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Nome sem acento e em minúsculas: é por ele que o nome não se repete.</summary>
    public string NormalizedName { get; private set; } = null!;

    public PaletteColor Color { get; private set; }

    /// <summary>O grupo; nulo numa etiqueta solta.</summary>
    public Guid? GroupId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public static Label Create(string name, PaletteColor color, Guid? groupId)
    {
        var label = new Label { GroupId = groupId };
        label.Apply(name, color);
        label.Raise(new LabelCatalogChanged());
        return label;
    }

    /// <summary>Uma etiqueta de um grupo com que a empresa nova nasce (ver <see cref="LabelGroup.CreateForNewTenant"/>).</summary>
    public static Label CreateForNewTenant(LabelGroup group, string name, PaletteColor color)
    {
        ArgumentNullException.ThrowIfNull(group);
        var label = new Label { GroupId = group.Id, TenantId = group.TenantId };
        label.Apply(name, color);
        return label;
    }

    public void Update(string name, PaletteColor color)
    {
        var before = (Name, Color);
        Apply(name, color);
        if (before != (Name, Color))
        {
            Raise(new LabelCatalogChanged());
        }
    }

    public void MarkRemoved() => Raise(new LabelCatalogChanged());

    /// <summary>"  Atacadão " → "atacadao": sem acento, em minúsculas e com um espaço só entre as palavras.</summary>
    public static string Normalize(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var character in name.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(character))
            {
                if (builder.Length > 0 && builder[^1] != ' ')
                {
                    builder.Append(' ');
                }

                continue;
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }

    private void Apply(string name, PaletteColor color)
    {
        Name = name.Trim();
        NormalizedName = Normalize(name);
        Color = color;
    }
}

/// <summary>
/// Uma etiqueta num registro do app: o escopo (<c>task</c>) e o id do registro. O app que guarda as
/// marcações nas tabelas dele não usa esta (e conta o uso por <see cref="ILabelUsage"/>).
/// </summary>
public sealed class LabelAssignment : ITenantOwned
{
    public const int MaxScopeLength = 40;

    private LabelAssignment()
    {
    }

    internal LabelAssignment(string scope, Guid itemId, Guid labelId, DateTimeOffset createdAt)
    {
        Scope = scope;
        ItemId = itemId;
        LabelId = labelId;
        CreatedAt = createdAt;
    }

    public Guid TenantId { get; private set; }

    public string Scope { get; private set; } = null!;

    public Guid ItemId { get; private set; }

    public Guid LabelId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>As etiquetas da empresa mudaram (criadas, renomeadas, recoloridas, tiradas, ou um grupo).</summary>
[DomainEvent("labels.changed")]
public sealed record LabelCatalogChanged : IDomainEvent;
