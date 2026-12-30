using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Foundation.Messaging;

/// <summary>
/// Uma mensagem do barramento no envelope CloudEvents 1.0 (formato estruturado JSON), com as extensões
/// do ecossistema: <c>tenantid</c>, <c>traceparent</c>/<c>tracestate</c>, <c>expiresat</c> (comandos) e
/// <c>correlationid</c> (resultados). O schema está em <c>schemas/envelope/cloudevent.v1.json</c>.
/// </summary>
public sealed record CloudEvent
{
    public const string CurrentSpecVersion = "1.0";
    public const string JsonContentType = "application/json";

    internal static readonly JsonSerializerOptions DataOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private static readonly JsonSerializerOptions EnvelopeOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [JsonPropertyName("specversion")]
    public string SpecVersion { get; init; } = CurrentSpecVersion;

    /// <summary>UUID v7. Chave de deduplicação no barramento (<c>Nats-Msg-Id</c>) e nos consumidores.</summary>
    [JsonPropertyName("id")]
    public required Guid Id { get; init; }

    /// <summary><c>foundation://&lt;app&gt;</c>.</summary>
    [JsonPropertyName("source")]
    public required string Source { get; init; }

    [JsonPropertyName("type")]
    public required string Type { get; init; }

    /// <summary>A entidade: <c>&lt;tipo&gt;/&lt;id&gt;</c>.</summary>
    [JsonPropertyName("subject")]
    public string? Subject { get; init; }

    [JsonPropertyName("time")]
    public required DateTimeOffset Time { get; init; }

    [JsonPropertyName("datacontenttype")]
    public string DataContentType { get; init; } = JsonContentType;

    [JsonPropertyName("tenantid")]
    public Guid? TenantId { get; init; }

    /// <summary>A empresa pelo id comum a todos os apps (a organização no provedor de identidade).</summary>
    [JsonPropertyName("orgid")]
    public string? OrganizationId { get; init; }

    [JsonPropertyName("traceparent")]
    public string? TraceParent { get; init; }

    [JsonPropertyName("tracestate")]
    public string? TraceState { get; init; }

    /// <summary>Só em comandos: depois disto o consumidor recusa em vez de executar.</summary>
    [JsonPropertyName("expiresat")]
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Em resultados: o id da mensagem que originou esta.</summary>
    [JsonPropertyName("correlationid")]
    public Guid? CorrelationId { get; init; }

    [JsonPropertyName("data")]
    public required JsonElement Data { get; init; }

    /// <summary>
    /// Monta uma mensagem nova com id UUID v7, a hora de agora e o trace da atividade corrente (o span de
    /// quem publica), para o consumidor ligar o processamento dele ao trace de origem.
    /// </summary>
    /// <param name="entity">A entidade (<c>contact/0192...</c>); vai no <c>subject</c> do envelope.</param>
    /// <param name="id">
    /// Um id já decidido, para fato que só acontece uma vez por entidade e pode ser gravado de novo (ver
    /// <see cref="MessageIds.Stable"/>). Sem ele, um UUID v7 novo.
    /// </param>
    public static CloudEvent Create<TData>(
        string source,
        string type,
        TData data,
        string? entity = null,
        Guid? tenantId = null,
        Guid? correlationId = null,
        DateTimeOffset? expiresAt = null,
        TimeProvider? timeProvider = null,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var activity = Activity.Current;

        return new CloudEvent
        {
            Id = id ?? Guid.CreateVersion7(now),
            Source = source,
            Type = type,
            Subject = entity,
            Time = now,
            TenantId = tenantId,
            TraceParent = activity is { IdFormat: ActivityIdFormat.W3C } ? activity.Id : null,
            TraceState = activity?.TraceStateString,
            ExpiresAt = expiresAt,
            CorrelationId = correlationId,
            Data = JsonSerializer.SerializeToElement(data, DataOptions),
        };
    }

    /// <summary>Os dados como o tipo do contrato.</summary>
    /// <exception cref="JsonException">Os dados não têm a forma do tipo pedido.</exception>
    public TData DataAs<TData>() =>
        Data.Deserialize<TData>(DataOptions) ?? throw new JsonException($"Os dados de {Type} vieram vazios.");

    public byte[] ToJsonBytes() => JsonSerializer.SerializeToUtf8Bytes(this, EnvelopeOptions);

    public JsonElement ToJsonElement() => JsonSerializer.SerializeToElement(this, EnvelopeOptions);

    /// <exception cref="JsonException">Não é um envelope CloudEvents legível.</exception>
    public static CloudEvent Parse(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize<CloudEvent>(json, EnvelopeOptions) ?? throw new JsonException("Envelope vazio.");

    /// <summary>O contexto de trace de quem publicou, para o span do consumidor apontar para ele.</summary>
    public ActivityContext? ProducerContext() =>
        TraceParent is { } traceParent && ActivityContext.TryParse(traceParent, TraceState, out var context) ? context : null;
}
