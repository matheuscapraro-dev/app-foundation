using System.Collections.Concurrent;
using System.Text.Json;
using Json.Schema;

namespace Foundation.Contracts;

/// <summary>Uma violação do contrato: onde (ponteiro JSON) e o quê.</summary>
public sealed record ContractViolation(string Location, string Message);

/// <param name="PersonalData">Marcado com <c>x-personal-data</c> no schema: nunca em log, trace ou métrica.</param>
public sealed record DataField(string Name, bool Required, bool PersonalData);

/// <summary>
/// Valida uma mensagem contra o envelope e o schema do tipo dela. Quem publica valida antes de mandar
/// (um bug vira erro no produtor, não lixo no barramento); o CI valida os exemplos.
/// </summary>
public static class ContractSchemas
{
    public const string EnvelopeSchema = "schemas/envelope/cloudevent.v1.json";

    /// <summary>
    /// Um schema por arquivo, carregado uma vez só. <c>Lazy</c> e não só o dicionário: o <c>GetOrAdd</c> pode
    /// rodar a fábrica duas vezes em paralelo, e o JsonSchema.Net recusa registrar o mesmo <c>$id</c> de novo
    /// ("Overwriting registered schemas is not permitted"), derrubando a validação na primeira carga.
    /// </summary>
    private static readonly ConcurrentDictionary<string, Lazy<JsonSchema>> Cache = new(StringComparer.Ordinal);

    private static readonly EvaluationOptions Options = new()
    {
        OutputFormat = OutputFormat.List,
        RequireFormatValidation = true,
    };

    /// <summary>Valida o envelope inteiro e, se o tipo está no catálogo, os dados contra o schema dele.</summary>
    /// <returns>Lista vazia quando a mensagem está de acordo.</returns>
    public static IReadOnlyList<ContractViolation> Validate(JsonElement message)
    {
        var violations = new List<ContractViolation>(Evaluate(EnvelopeSchema, message, prefix: string.Empty));

        if (message.ValueKind == JsonValueKind.Object
            && message.TryGetProperty("type", out var typeElement)
            && typeElement.ValueKind == JsonValueKind.String)
        {
            var type = typeElement.GetString()!;
            if (ContractCatalog.Find(type) is not { } entry)
            {
                violations.Add(new ContractViolation("/type", $"O tipo '{type}' não está no catálogo desta versão dos contratos."));
            }
            else if (message.TryGetProperty("data", out var data))
            {
                violations.AddRange(Evaluate(entry.Schema, data, prefix: "/data"));
            }
        }

        return violations;
    }

    /// <summary>Valida só os dados de um tipo (antes de montar o envelope).</summary>
    /// <exception cref="ArgumentException">O tipo não está no catálogo.</exception>
    public static IReadOnlyList<ContractViolation> ValidateData(string type, JsonElement data)
    {
        var entry = ContractCatalog.Find(type) ?? throw new ArgumentException($"O tipo '{type}' não está no catálogo.", nameof(type));
        return Evaluate(entry.Schema, data, prefix: string.Empty);
    }

    /// <summary>
    /// Os campos de primeiro nível dos dados de um tipo, com os obrigatórios marcados. Serve a quem lê os
    /// dados por caminho (os mapeamentos de um conector) para conferir, na subida, que o campo existe na versão.
    /// </summary>
    /// <exception cref="ArgumentException">O tipo não está no catálogo.</exception>
    public static IReadOnlyList<DataField> DataFields(string type)
    {
        var entry = ContractCatalog.Find(type) ?? throw new ArgumentException($"O tipo '{type}' não está no catálogo.", nameof(type));
        using var schema = JsonDocument.Parse(ContractCatalog.ReadResource(entry.Schema));
        var root = schema.RootElement;
        var required = root.TryGetProperty("required", out var list)
            ? list.EnumerateArray().Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal)
            : [];
        return root.TryGetProperty("properties", out var properties)
            ? [.. properties.EnumerateObject().Select(property => new DataField(
                property.Name,
                required.Contains(property.Name),
                property.Value.TryGetProperty("x-personal-data", out var personal) && personal.ValueKind == JsonValueKind.True))]
            : [];
    }

    private static List<ContractViolation> Evaluate(string schemaPath, JsonElement instance, string prefix)
    {
        var schema = Cache.GetOrAdd(
            schemaPath,
            path => new Lazy<JsonSchema>(() => JsonSchema.FromText(ContractCatalog.ReadResource(path)), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        var result = schema.Evaluate(instance, Options);
        if (result.IsValid)
        {
            return [];
        }

        return
        [
            .. (result.Details ?? [])
                .Where(detail => !detail.IsValid && detail.Errors is { Count: > 0 })
                .SelectMany(detail => detail.Errors!.Select(error =>
                    new ContractViolation(prefix + detail.InstanceLocation, $"{error.Key}: {error.Value}"))),
        ];
    }
}
