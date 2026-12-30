using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace Foundation.Audit;

/// <summary>
/// O que o app diz à auditoria. Sem nada, toda entidade do modelo é auditada com o nome da classe em
/// minúsculas e hífen (<c>DealDocument</c> vira <c>deal-document</c>) e cada uma é a própria raiz.
/// </summary>
public sealed class AuditOptions
{
    public const string SectionName = "Audit";

    private readonly Dictionary<Type, AuditEntityRules> _entities = [];
    private readonly HashSet<Type> _ignored = [];

    /// <summary>Desligado, nada é gravado (o interceptor continua registrado).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Texto maior que isto é cortado, com a marca de que foi cortado.</summary>
    public int MaxTextLength { get; set; } = 20_000;

    /// <summary>A permissão para ler a trilha. Obrigatória para ligar as rotas.</summary>
    public string? ReadPermission { get; set; }

    /// <summary>
    /// Campo cujo nome contém um destes pedaços é tratado como sensível: registra que mudou, sem o valor.
    /// Soma-se a <c>[AuditMasked]</c>.
    /// </summary>
    public IList<string> MaskedNameParts { get; } =
        ["Password", "Secret", "Token", "ApiKey", "Credential", "Cipher", "PrivateKey"];

    /// <summary>Entidades destes namespaces ficam de fora (bibliotecas e filas do barramento).</summary>
    public IList<string> IgnoredNamespaces { get; } = ["Microsoft.", "Foundation.Messaging"];

    /// <summary>Tira uma entidade da trilha (fila, projeção de outro app, índice). Vale para as derivadas.</summary>
    public AuditOptions Ignore<TEntity>()
        where TEntity : class
    {
        _ignored.Add(typeof(TEntity));
        return this;
    }

    /// <summary>As regras de uma entidade: nome estável, raiz, campos fora e campos sensíveis.</summary>
    public AuditEntityOptions<TEntity> Entity<TEntity>()
        where TEntity : class
    {
        if (!_entities.TryGetValue(typeof(TEntity), out var rules))
        {
            _entities[typeof(TEntity)] = rules = new AuditEntityRules();
        }

        return new AuditEntityOptions<TEntity>(this, rules);
    }

    internal bool IsIgnored(Type type)
    {
        if (type.Namespace is { } ns && IgnoredNamespaces.Any(prefix => ns.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return true;
        }

        for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            if (_ignored.Contains(current))
            {
                return true;
            }
        }

        return false;
    }

    internal AuditEntityRules? RulesFor(Type type)
    {
        for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            if (_entities.TryGetValue(current, out var rules))
            {
                return rules;
            }
        }

        return null;
    }

    /// <summary>Os tipos que se listam na trilha de <paramref name="parent"/>, com o campo que aponta para ele.</summary>
    internal IEnumerable<(Type Child, string KeyProperty)> ListedIn(Type parent) =>
        from entity in _entities
        from listing in entity.Value.Listings
        where listing.Parent == parent
        select (entity.Key, listing.KeyProperty);

    internal string NameOf(Type type) => RulesFor(type)?.Name ?? DefaultName(type);

    internal bool IsMaskedName(string property) =>
        MaskedNameParts.Any(part => property.Contains(part, StringComparison.OrdinalIgnoreCase));

    internal static string DefaultName(Type type)
    {
        var name = type.Name;
        var text = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            var letter = name[index];
            if (char.IsUpper(letter) && index > 0 && (char.IsLower(name[index - 1]) || (index + 1 < name.Length && char.IsLower(name[index + 1]))))
            {
                text.Append('-');
            }

            text.Append(char.ToLowerInvariant(letter));
        }

        return text.ToString();
    }
}

/// <summary>O registro maior a que outro pertence, lido de uma referência em texto.</summary>
public sealed record AuditRoot(Type Type, Guid Id)
{
    public static AuditRoot Of<TRoot>(Guid id)
        where TRoot : class => new(typeof(TRoot), id);
}

internal sealed class AuditEntityRules
{
    public string? Name { get; set; }

    public Type? RootType { get; set; }

    public string? RootKeyProperty { get; set; }

    /// <summary>Quando o campo da raiz é uma referência em texto: como ler dela o tipo e o id.</summary>
    public Func<string, AuditRoot?>? RootReference { get; set; }

    public string? LabelProperty { get; set; }

    /// <summary>O campo com o id do registro que dá nome a este (o arquivo de um anexo).</summary>
    public string? LabelReference { get; set; }

    /// <summary>Os campos que apontam para outro registro sem chave estrangeira no banco.</summary>
    public Dictionary<string, Type> References { get; } = new(StringComparer.Ordinal);

    /// <summary>O que dizer deste registro ao lado do nome, onde ele dá nome a outro (o tamanho do arquivo, no anexo).</summary>
    public List<string> Facts { get; } = [];

    /// <summary>Os registros maiores em cuja trilha a criação e a exclusão deste também aparecem.</summary>
    public List<(Type Parent, string KeyProperty)> Listings { get; } = [];

    public HashSet<string> Ignored { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Masked { get; } = new(StringComparer.Ordinal);

    /// <summary>Os campos compostos abertos, com o nome da propriedade que dá nome aos itens das listas de dentro.</summary>
    public Dictionary<string, string?> Unfolded { get; } = new(StringComparer.Ordinal);
}

public sealed class AuditEntityOptions<TEntity>
    where TEntity : class
{
    private readonly AuditOptions _options;
    private readonly AuditEntityRules _rules;

    internal AuditEntityOptions(AuditOptions options, AuditEntityRules rules)
    {
        _options = options;
        _rules = rules;
    }

    /// <summary>
    /// O nome estável do tipo na trilha (<c>deal</c>): minúsculas, números e hífen. Renomear a classe não
    /// muda o nome; mudar o nome aqui separa o passado do futuro.
    /// </summary>
    public AuditEntityOptions<TEntity> Name(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > AuditEntry.MaxTypeLength || name.Any(letter => !(char.IsAsciiLetterLower(letter) || char.IsAsciiDigit(letter) || letter == '-')))
        {
            throw new ArgumentException($"Nome de auditoria inválido: '{name}'. Use minúsculas, números e hífen.", nameof(name));
        }

        _rules.Name = name;
        return this;
    }

    /// <summary>
    /// Este registro pertence a outro maior (o documento, à venda): a auditoria da raiz traz também as
    /// mudanças dele. <paramref name="rootKey"/> é a propriedade com o id da raiz. Quando o dono também pertence
    /// a outro (a etapa, ao plano; o plano, ao pedido), a linha sobe até o último, pelos donos carregados na
    /// mesma gravação.
    /// </summary>
    public AuditEntityOptions<TEntity> PartOf<TRoot>(Expression<Func<TEntity, object?>> rootKey)
        where TRoot : class
    {
        _rules.RootType = typeof(TRoot);
        _rules.RootKeyProperty = PropertyName(rootKey);
        _rules.RootReference = null;
        return this;
    }

    /// <summary>
    /// O mesmo, para o registro que guarda a quem pertence como uma referência em texto e pode pertencer a
    /// tipos diferentes (a nota da plataforma, cujo alvo é <c>app/tipo/id</c>). <paramref name="resolve"/> lê
    /// a referência; nulo quando ela não é de um registro deste app, e então a linha é a própria raiz.
    /// A referência não aparece como campo: é o endereço, não um dado do registro.
    /// </summary>
    public AuditEntityOptions<TEntity> PartOf(Expression<Func<TEntity, string?>> reference, Func<string, AuditRoot?> resolve)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(resolve);
        var property = reference.Body is MemberExpression { Member: PropertyInfo member }
            ? member.Name
            : throw new ArgumentException("Aponte uma propriedade da entidade (x => x.Campo).", nameof(reference));
        _rules.RootType = null;
        _rules.RootKeyProperty = property;
        _rules.RootReference = resolve;
        _rules.Ignored.Add(property);
        return this;
    }

    /// <summary>
    /// O campo que dá nome ao registro na trilha (o título, o nome do arquivo). Sem isto, vale o campo
    /// <c>Title</c> ou <c>Name</c>, se o registro tiver um de texto.
    /// </summary>
    public AuditEntityOptions<TEntity> Label(Expression<Func<TEntity, object?>> property)
    {
        _rules.LabelProperty = PropertyName(property);
        return this;
    }

    /// <summary>
    /// O nome deste registro é o de outro, que ele só aponta (o anexo leva o nome do arquivo):
    /// <paramref name="reference"/> é o campo com o id desse outro. A trilha resolve o nome na leitura.
    /// </summary>
    public AuditEntityOptions<TEntity> LabelFrom(Expression<Func<TEntity, object?>> reference)
    {
        _rules.LabelReference = PropertyName(reference);
        return this;
    }

    /// <summary>
    /// O campo guarda o id de um <typeparamref name="TTarget"/> sem chave estrangeira no banco (o arquivo de origem de uma
    /// edição, o cadastro que veio de outro app): a trilha mostra o nome dele no lugar do id.
    /// </summary>
    public AuditEntityOptions<TEntity> RefersTo<TTarget>(Expression<Func<TEntity, object?>> reference)
        where TTarget : class
    {
        _rules.References[PropertyName(reference)] = typeof(TTarget);
        return this;
    }

    /// <summary>
    /// O que dizer deste registro ao lado do nome quando ele dá nome a outro (<see cref="LabelFrom"/>): do arquivo, o tamanho
    /// e a assinatura, na linha do anexo. Campo protegido ou fora da trilha não aparece.
    /// </summary>
    public AuditEntityOptions<TEntity> Facts(params Expression<Func<TEntity, object?>>[] properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        _rules.Facts.AddRange(properties.Select(PropertyName).Except(_rules.Facts));
        return this;
    }

    /// <summary>
    /// Este registro tem a própria trilha, mas nasce e sai dentro de outro (a venda, na conta): a criação, a
    /// exclusão e a restauração dele aparecem também na auditoria de <typeparamref name="TParent"/>.
    /// As mudanças de campo ficam só na trilha dele. <paramref name="parentKey"/> é o campo com o id do pai.
    /// </summary>
    public AuditEntityOptions<TEntity> ListedIn<TParent>(Expression<Func<TEntity, object?>> parentKey)
        where TParent : class
    {
        _rules.Listings.Add((typeof(TParent), PropertyName(parentKey)));
        return this;
    }

    /// <summary>Um campo que não interessa à trilha (contador, valor derivado).</summary>
    public AuditEntityOptions<TEntity> Ignore(Expression<Func<TEntity, object?>> property)
    {
        _rules.Ignored.Add(PropertyName(property));
        return this;
    }

    /// <summary>
    /// O mesmo, pelo nome no modelo: para o campo que só existe no mapeamento (uma lista privada gravada como coluna).
    /// </summary>
    public AuditEntityOptions<TEntity> Ignore(string property)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(property);
        _rules.Ignored.Add(property);
        return this;
    }

    /// <summary>Um campo sensível: registra que mudou, sem o valor.</summary>
    public AuditEntityOptions<TEntity> Mask(Expression<Func<TEntity, object?>> property)
    {
        _rules.Masked.Add(PropertyName(property));
        return this;
    }

    /// <summary>
    /// Um campo que guarda um valor composto inteiro (uma tabela de preços em <c>jsonb</c>): em vez do valor
    /// todo, antes e depois, a trilha guarda cada parte que mudou como um campo (<c>Tabela.Margem</c>,
    /// <c>Tabela.Opcoes.Corte</c>). Uma lista dentro dele entra inteira, como um campo só.
    /// </summary>
    public AuditEntityOptions<TEntity> Unfold(Expression<Func<TEntity, object?>> property)
    {
        _rules.Unfolded[PropertyName(property)] = null;
        return this;
    }

    /// <summary>
    /// O mesmo, abrindo também as listas (o próprio campo ou as de dentro dele) cujos itens têm nome:
    /// <paramref name="itemName"/> é a propriedade com ele (<c>nameof(Etapa.Nome)</c>). A trilha diz
    /// <c>Fluxos.Usinagem.Etapas.Cortar.Dias</c>, e o item que entrou ou saiu vai inteiro. Lista com item sem
    /// nome, ou com nome repetido, entra inteira.
    /// </summary>
    public AuditEntityOptions<TEntity> Unfold(Expression<Func<TEntity, object?>> property, string itemName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
        // O nome como o valor composto o escreve em JSON: a primeira letra minúscula.
        _rules.Unfolded[PropertyName(property)] = System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(itemName);
        return this;
    }

    /// <summary>De volta às opções, para encadear outra entidade.</summary>
    public AuditOptions And() => _options;

    private static string PropertyName(Expression<Func<TEntity, object?>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var body = expression.Body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert
            ? convert.Operand
            : expression.Body;
        return body is MemberExpression { Member: PropertyInfo property }
            ? property.Name
            : throw new ArgumentException("Aponte uma propriedade da entidade (x => x.Campo).", nameof(expression));
    }
}
