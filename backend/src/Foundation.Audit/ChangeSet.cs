using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Foundation.Audit;

/// <summary>Como um valor composto se abre em partes.</summary>
/// <param name="ItemNames">Os campos que podem dar nome aos itens de uma lista; vale o primeiro que todos têm sem repetir.</param>
/// <param name="ByPosition">Uma lista sem nome abre pela posição (o terceiro bloco da página), em vez de entrar inteira.</param>
internal sealed record Unfolding(IReadOnlyList<string> ItemNames, bool ByPosition = false)
{
    public static readonly Unfolding Objects = new([]);
}

/// <summary>Os campos mudados de um registro, na ordem em que apareceram, um por campo.</summary>
internal sealed class ChangeSet(int maxTextLength)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly List<string> _order = [];
    private readonly Dictionary<string, Change> _changes = new(StringComparer.Ordinal);

    public bool IsEmpty => _changes.Count == 0;

    /// <summary>Acima desta profundidade, um valor composto aberto é guardado inteiro.</summary>
    private const int MaxDepth = 10;

    /// <summary>
    /// Um campo que mudou. Com <paramref name="unfold"/>, um valor composto não entra inteiro: cada parte que
    /// mudou vira um campo próprio (<c>Tabela.Margens.Padrao</c>). Lista se abre pelo nome dos itens: a posição de
    /// uma linha muda quando outra entra. Pela posição, só quando quem chama pede.
    /// </summary>
    public void Add(string field, object? before, object? after, bool masked, Unfolding? unfold = null)
    {
        var truncated = false;
        var (old, current) = masked ? (null, null) : (Node(before, ref truncated), Node(after, ref truncated));
        if (unfold is null || masked || !TryOpen(field, old, current, unfold, depth: 0))
        {
            Put(field, new Change(old, current, masked, truncated));
        }
    }

    /// <summary>Abre o valor nas partes que mudaram; falso quando ele não se abre e deve entrar inteiro.</summary>
    private bool TryOpen(string field, JsonNode? before, JsonNode? after, Unfolding unfold, int depth)
    {
        if (depth >= MaxDepth)
        {
            return false;
        }

        if (AreObjects(before, after))
        {
            Open(field, (JsonObject?)before, (JsonObject?)after, unfold, depth);
            return true;
        }

        if (before is not JsonArray old || after is not JsonArray current)
        {
            return false;
        }

        foreach (var itemName in unfold.ItemNames)
        {
            if (ByName(old, itemName) is { } was && ByName(current, itemName) is { } now)
            {
                OpenItems(field, was, now, unfold, depth);
                return true;
            }
        }

        return unfold.ByPosition && TryOpenByPosition(field, old, current, unfold, depth);
    }

    /// <summary>
    /// Os itens de uma lista sem nome, pela posição (a contar de 1): tira o começo e o fim que ficaram iguais, e o meio são
    /// itens que mudaram no lugar, ou que entraram ou saíram ali. Quando não dá para dizer qual, a lista entra inteira.
    /// </summary>
    private bool TryOpenByPosition(string field, JsonArray before, JsonArray after, Unfolding unfold, int depth)
    {
        if (before.Concat(after).Any(item => item is not JsonObject))
        {
            return false;
        }

        var shared = Math.Min(before.Count, after.Count);
        var start = 0;
        while (start < shared && JsonNode.DeepEquals(before[start], after[start]))
        {
            start++;
        }

        var end = 0;
        while (end < shared - start && JsonNode.DeepEquals(before[^(end + 1)], after[^(end + 1)]))
        {
            end++;
        }

        var (gone, came) = (before.Count - start - end, after.Count - start - end);
        if (gone != came && gone != 0 && came != 0)
        {
            return false;
        }

        for (var index = start; index < start + Math.Max(gone, came); index++)
        {
            var (old, current) = (gone == 0 ? null : before[index], came == 0 ? null : after[index]);
            var part = $"{field}.{index + 1}";
            if (JsonNode.DeepEquals(old, current))
            {
                continue;
            }

            if (old is null || current is null || !TryOpen(part, old, current, unfold, depth + 1))
            {
                Put(part, new Change(old?.DeepClone(), current?.DeepClone(), Masked: false, Truncated: false));
            }
        }

        return true;
    }

    private void Open(string field, JsonObject? before, JsonObject? after, Unfolding unfold, int depth)
    {
        foreach (var key in (before ?? []).Select(pair => pair.Key).Union((after ?? []).Select(pair => pair.Key), StringComparer.Ordinal).ToList())
        {
            var (old, current) = (before?[key], after?[key]);
            if (JsonNode.DeepEquals(old, current))
            {
                continue;
            }

            // O nome da parte como o do campo: a primeira letra maiúscula, como a propriedade na classe.
            var part = $"{field}.{char.ToUpperInvariant(key[0])}{key[1..]}";
            if (!TryOpen(part, old, current, unfold, depth + 1))
            {
                Put(part, new Change(old?.DeepClone(), current?.DeepClone(), Masked: false, Truncated: false));
            }
        }
    }

    /// <summary>
    /// Os itens de uma lista, casados pelo nome: o que mudou abre parte a parte (<c>Fluxos.Usinagem.Dias</c>); o que
    /// entrou ou saiu vai inteiro, numa linha. A ordem não conta, a menos que só ela tenha mudado.
    /// </summary>
    private void OpenItems(string field, Dictionary<string, JsonObject> before, Dictionary<string, JsonObject> after, Unfolding unfold, int depth)
    {
        var moved = true;
        foreach (var name in before.Keys.Union(after.Keys, StringComparer.Ordinal).ToList())
        {
            var (old, current) = (before.GetValueOrDefault(name), after.GetValueOrDefault(name));
            if (JsonNode.DeepEquals(old, current))
            {
                continue;
            }

            moved = false;
            // O ponto separa os níveis do caminho: o de dentro de um nome ("Corte 2.5") vira um parecido.
            var part = $"{field}.{name.Replace('.', '\u2024')}";
            if (old is null || current is null || !TryOpen(part, old, current, unfold, depth + 1))
            {
                Put(part, new Change(old?.DeepClone(), current?.DeepClone(), Masked: false, Truncated: false));
            }
        }

        if (moved && !before.Keys.SequenceEqual(after.Keys, StringComparer.Ordinal))
        {
            Put(field, new Change(Names(before), Names(after), Masked: false, Truncated: false));
        }

        static JsonArray Names(Dictionary<string, JsonObject> items) => [.. items.Keys.Select(name => JsonValue.Create(name))];
    }

    /// <summary>Os itens pelo nome; nulo quando algum não é objeto, não tem nome ou repete o de outro.</summary>
    private static Dictionary<string, JsonObject>? ByName(JsonArray items, string itemName)
    {
        var named = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item is not JsonObject row
                || row[itemName] is not JsonValue value
                || !value.TryGetValue<string>(out var name)
                || string.IsNullOrWhiteSpace(name)
                || !named.TryAdd(name, row))
            {
                return null;
            }
        }

        return named;
    }

    /// <summary>Dois lados que se comparam parte a parte: objetos, ou um objeto que nasceu ou saiu.</summary>
    private static bool AreObjects(JsonNode? before, JsonNode? after) =>
        (before, after) is (JsonObject, JsonObject) or (JsonObject, null) or (null, JsonObject);

    private void Put(string field, Change change)
    {
        // O mesmo campo duas vezes é a troca de um valor composto inteiro: sai o antigo, entra o novo.
        if (_changes.TryGetValue(field, out var existing))
        {
            change = new Change(existing.Before ?? change.Before, change.After ?? existing.After, change.Masked || existing.Masked, change.Truncated || existing.Truncated);
        }
        else
        {
            _order.Add(field);
        }

        if (!change.Masked && JsonNode.DeepEquals(change.Before, change.After))
        {
            _changes.Remove(field);
            _order.Remove(field);
            return;
        }

        _changes[field] = change;
    }

    public string ToJson()
    {
        var list = new JsonArray();
        foreach (var field in _order)
        {
            var change = _changes[field];
            var item = new JsonObject { ["field"] = field };
            if (change.Masked)
            {
                item["masked"] = true;
            }
            else
            {
                item["before"] = change.Before?.DeepClone();
                item["after"] = change.After?.DeepClone();
            }

            if (change.Truncated)
            {
                item["truncated"] = true;
            }

            list.Add(item);
        }

        return list.ToJsonString(Json);
    }

    private JsonNode? Node(object? value, ref bool truncated)
    {
        switch (value)
        {
            case null:
                return null;
            case string text when text.Length > maxTextLength:
                truncated = true;
                return JsonValue.Create(text[..maxTextLength]);
            case string text:
                return JsonValue.Create(text);
            case byte[] bytes:
                // Conteúdo binário não entra na trilha: só o tamanho, para dizer que mudou.
                return JsonValue.Create($"({bytes.Length} bytes)");
        }

        try
        {
            return JsonSerializer.SerializeToNode(value, value.GetType(), Json);
        }
        catch (NotSupportedException)
        {
            return JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture));
        }
    }

    private sealed record Change(JsonNode? Before, JsonNode? After, bool Masked, bool Truncated);
}
