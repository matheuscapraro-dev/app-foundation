using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Application.Paging;

namespace Foundation.Audit;

/// <summary>O contexto do app, visto pela auditoria. Tabela com <c>modelBuilder.AddFoundationAudit()</c>.</summary>
public interface IAuditDbContext
{
    DbSet<AuditEntry> AuditEntries { get; }
}

/// <summary>Um conteúdo que mora fora do banco, como a trilha o identifica (ver <see cref="AuditTrail.RecordDocument"/>).</summary>
/// <param name="EntityType">O nome estável do tipo (<c>site-entry</c>).</param>
/// <param name="EntityId">O id dele lá fora (o caminho do arquivo).</param>
/// <param name="Label">O nome que a pessoa reconhece.</param>
/// <param name="RootType">O registro maior em cuja trilha a mudança aparece (o rascunho); nulo quando é ele mesmo.</param>
/// <param name="RootId">O id do registro maior.</param>
public sealed record AuditDocument(string EntityType, string EntityId, string? Label = null, string? RootType = null, string? RootId = null);

/// <summary>
/// As ações que a pessoa faz sem mudar dado (exportar, revelar um segredo, enviar ao cliente) e as
/// gravações que passam por fora do contexto (<c>ExecuteUpdate</c>, <c>ExecuteDelete</c>, SQL direto).
/// A linha entra na próxima gravação do contexto, junto com o que o caso de uso fizer.
/// </summary>
public sealed class AuditTrail(
    IAuditDbContext db,
    IOptions<AuditOptions> options,
    AuditScope scope,
    IAuditActorProvider actors,
    ITenantContext tenantContext,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly AuditModel? _model;

    /// <summary>Com o nome do registro na linha, quando o caso de uso já o carregou no contexto.</summary>
    public AuditTrail(
        IAuditDbContext db,
        IOptions<AuditOptions> options,
        AuditScope scope,
        IAuditActorProvider actors,
        ITenantContext tenantContext,
        TimeProvider timeProvider,
        AuditModel model)
        : this(db, options, scope, actors, tenantContext, timeProvider)
    {
        _model = model;
    }

    /// <param name="action">Código estável (<c>deal.exported</c>): assunto, ponto, o que aconteceu.</param>
    /// <param name="entityId">O id do registro.</param>
    /// <param name="reason">O motivo que a pessoa deu, quando a ação pede um.</param>
    /// <param name="details">O que ajuda a entender depois (quantas linhas, para quem). Nunca segredo.</param>
    public void Record<TEntity>(string action, object entityId, string? reason = null, object? details = null)
        where TEntity : class =>
        Record(action, options.Value.NameOf(typeof(TEntity)), Convert.ToString(entityId, System.Globalization.CultureInfo.InvariantCulture)!, reason, details);

    /// <inheritdoc cref="Record{TEntity}"/>
    /// <param name="entityType">O nome estável do tipo, quando não há entidade (<c>report</c>).</param>
    public void Record(string action, string entityType, string entityId, string? reason = null, object? details = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);
        if (action.Length > AuditEntry.MaxActionLength)
        {
            throw new ArgumentException($"Código de ação com mais de {AuditEntry.MaxActionLength} caracteres.", nameof(action));
        }

        if (!options.Value.Enabled || scope.Mode == AuditMode.Off)
        {
            return;
        }

        var entry = NewEntry(AuditOperation.Action, AuditTarget.Of(entityType, entityId, TrackedLabel(entityType, entityId)), changes: "[]");
        db.AuditEntries.Add(entry.AsAction(action, reason, details is null ? null : JsonSerializer.Serialize(details, details.GetType(), Json)));
    }

    /// <summary>
    /// O que mudou num conteúdo que mora fora do banco (um arquivo no repositório, um registro em outro sistema): a linha
    /// é igual à de uma entidade, com cada campo que mudou, antes e depois, e a parte de dentro dos objetos aberta. Sem
    /// <paramref name="before"/> é uma criação; sem <paramref name="after"/>, uma exclusão; iguais, não há linha.
    /// </summary>
    /// <param name="itemNames">
    /// Os campos que dão nome aos itens das listas (<c>title</c>, <c>label</c>), para dizer o que mudou em cada um; sem
    /// nenhum deles, o item é dito pela posição.
    /// </param>
    public void RecordDocument(AuditDocument document, JsonObject? before, JsonObject? after, params IReadOnlyList<string> itemNames)
    {
        ArgumentNullException.ThrowIfNull(document);
        var settings = options.Value;
        if (!settings.Enabled || scope.Mode == AuditMode.Off || (before is null && after is null))
        {
            return;
        }

        var unfold = new Unfolding(itemNames, ByPosition: true);
        var changes = new ChangeSet(settings.MaxTextLength);
        foreach (var field in (before ?? []).Select(pair => pair.Key).Union((after ?? []).Select(pair => pair.Key), StringComparer.Ordinal))
        {
            var (old, current) = (before?[field], after?[field]);
            if (!JsonNode.DeepEquals(old, current))
            {
                changes.Add(field, ValueOf(old), ValueOf(current), settings.IsMaskedName(field), unfold);
            }
        }

        if (changes.IsEmpty && before is not null && after is not null)
        {
            return;
        }

        var operation = before is null ? AuditOperation.Created : after is null ? AuditOperation.Deleted : AuditOperation.Updated;
        var id = AuditInterceptor.Cut(document.EntityId);
        var target = new AuditTarget(document.EntityType, id, document.RootType ?? document.EntityType, document.RootId ?? id, document.Label);
        db.AuditEntries.Add(NewEntry(operation, target, changes.ToJson()));

        // Texto como texto, para valer o corte dos longos.
        static object? ValueOf(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node;
    }

    private AuditEntry NewEntry(AuditOperation operation, AuditTarget target, string changes) => new(
        tenantContext.TenantId,
        timeProvider.GetUtcNow(),
        Guid.CreateVersion7(),
        sequence: 0,
        operation,
        target,
        changes,
        scope.Actor ?? actors.Current,
        Activity.Current?.TraceId.ToString());

    /// <summary>
    /// O nome do registro, se ele está no contexto (quem retoma uma conexão acabou de carregá-la). Não vai ao banco: sem
    /// ele, a linha fica só com o tipo e o id.
    /// </summary>
    private string? TrackedLabel(string entityType, string entityId)
    {
        if (_model is null || db is not DbContext context
            || _model.EntityOf(context.Model, entityType) is not { } type || _model.LabelOf(type) is not { } label
            || type.FindPrimaryKey() is not { } key)
        {
            return null;
        }

        var tracked = context.ChangeTracker.Entries().FirstOrDefault(entry => entry.Metadata == type && AuditInterceptor.IdOf(entry, key) == entityId);
        return tracked?.Property(label.Name).CurrentValue as string;
    }
}

/// <summary>O que ler da trilha. Sem registro, a trilha inteira da empresa (a tela geral de auditoria).</summary>
/// <param name="EntityType">O nome estável do tipo (<c>deal</c>).</param>
/// <param name="EntityId">O id do registro; pede <paramref name="EntityType"/>.</param>
/// <param name="WholeRecord">Traz também o que pertence ao registro (os documentos da venda).</param>
/// <param name="Field">Só as linhas em que este campo mudou.</param>
public sealed record AuditQuery(
    string? EntityType = null,
    string? EntityId = null,
    bool WholeRecord = true,
    Guid? ActorId = null,
    string? Field = null,
    AuditOperation? Operation = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Page = 1,
    int PageSize = Paging.DefaultPageSize)
{
    /// <summary>
    /// Só as linhas destes tipos (as abas de um registro: só as notas, só os arquivos). Junto com
    /// <see cref="EntityId"/>, filtra dentro do registro e do que pertence a ele.
    /// </summary>
    public IReadOnlyList<string>? PartTypes { get; init; }

    /// <summary>Só o que foi feito por este tipo de autor (<see cref="AuditActorKinds"/>).</summary>
    public string? ActorKind { get; init; }

    /// <summary>Um trecho do nome do registro ou de quem fez.</summary>
    public string? Search { get; init; }
}

/// <summary>Uma fatia da trilha, da mais nova para a mais antiga, e de onde continuar (nulo: acabou).</summary>
public sealed record AuditSlice(IReadOnlyList<AuditEntryResponse> Items, string? Next);

/// <summary>Quantas linhas um tipo de registro tem na trilha consultada.</summary>
public sealed record AuditTypeCount(string EntityType, int Count);

/// <summary>Quem aparece na trilha consultada, e com quantas linhas.</summary>
public sealed record AuditActorCount(AuditActorResponse Actor, int Count);

/// <summary>
/// O resumo de uma trilha, para a tela montar as abas e os filtros sem baixar as linhas: quantas são, de que
/// tipos, de quem, e de quando a quando.
/// </summary>
public sealed record AuditSummary(
    int Total,
    IReadOnlyList<AuditTypeCount> Types,
    IReadOnlyList<AuditActorCount> Actors,
    DateTimeOffset? First,
    DateTimeOffset? Last);

public sealed record AuditChangeResponse(string Field, JsonElement? Before, JsonElement? After, bool Masked, bool Truncated)
{
    /// <summary>
    /// Quando o valor é o id de outro registro ou de uma pessoa, o nome que a pessoa reconhece (a empresa, o
    /// arquivo, o responsável). O id continua em <see cref="Before"/>; nulo quando não é um id ou ninguém o conhece.
    /// </summary>
    public string? BeforeLabel { get; init; }

    /// <summary>O mesmo que <see cref="BeforeLabel"/>, do valor novo.</summary>
    public string? AfterLabel { get; init; }
}

public sealed record AuditActorResponse(string Kind, Guid? Id, string? Name, string? Origin);

public sealed record AuditEntryResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid BatchId,
    AuditOperation Operation,
    string? Action,
    string EntityType,
    string EntityId,
    string RootType,
    string RootId,
    IReadOnlyList<AuditChangeResponse> Changes,
    JsonElement? Details,
    string? Reason,
    AuditActorResponse Actor)
{
    /// <summary>O nome do registro na hora da mudança; nulo quando ele não tem nome.</summary>
    public string? EntityLabel { get; init; }

    /// <summary>
    /// O que se sabe do registro que dá nome a este (o tamanho e a assinatura do arquivo de um anexo), como está hoje;
    /// nulo quando não há o que dizer.
    /// </summary>
    public IReadOnlyList<AuditFactResponse>? EntityFacts { get; init; }

    /// <summary>A linha é da exclusão de um registro que quem lê ainda pode trazer de volta (<see cref="AuditRestorer"/>).</summary>
    public bool Restorable { get; init; }
}

/// <summary>Um dado de outro registro: o tipo dele, o campo e o valor.</summary>
public sealed record AuditFactResponse(string EntityType, string Field, JsonElement Value);

/// <summary>A leitura da trilha, sempre dentro da empresa do escopo, da mudança mais nova para a mais antiga.</summary>
public sealed class AuditReader(IAuditDbContext db, ITenantContext tenantContext, TimeProvider timeProvider)
{
    /// <summary>O período que o resumo da empresa inteira olha quando ninguém diz outro.</summary>
    public static readonly TimeSpan DefaultSummaryWindow = TimeSpan.FromDays(30);

    private readonly AuditReferences? _references;

    public AuditReader(IAuditDbContext db, ITenantContext tenantContext)
        : this(db, tenantContext, TimeProvider.System)
    {
    }

    /// <summary>Com os nomes dos registros apontados e os registros listados no pai (<see cref="AuditReferences"/>).</summary>
    public AuditReader(IAuditDbContext db, ITenantContext tenantContext, TimeProvider timeProvider, AuditReferences references)
        : this(db, tenantContext, timeProvider)
    {
        _references = references;
    }

    private async Task<IReadOnlyList<AuditEntryResponse>> ResponsesAsync(IReadOnlyList<AuditEntry> rows, CancellationToken cancellationToken)
    {
        IReadOnlyList<AuditEntryResponse> entries = [.. rows.Select(ToResponse)];
        return _references is null ? entries : await _references.NameAsync(entries, cancellationToken);
    }

    /// <summary>As linhas por página numerada, com o total. Para a tela, prefira <see cref="ReadAsync"/>.</summary>
    public async Task<PagedResult<AuditEntryResponse>> ListAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, Paging.MaxPageSize);

        if (Filter(query) is not { } entries)
        {
            return PagedResult<AuditEntryResponse>.Create([], page, pageSize, 0);
        }

        var rows = await entries
            .OrderByDescending(entry => entry.OccurredAt)
            .ThenByDescending(entry => entry.Sequence)
            .ThenByDescending(entry => entry.Id)
            .ToPagedResultAsync(page, pageSize, cancellationToken);

        return PagedResult<AuditEntryResponse>.Create(await ResponsesAsync(rows.Items, cancellationToken), rows.Page, rows.PageSize, rows.TotalCount);
    }

    /// <summary>
    /// Uma fatia da trilha a partir de um ponto (<paramref name="cursor"/>, o <see cref="AuditSlice.Next"/> da
    /// fatia anterior), sem contar o total: o custo é o mesmo na primeira fatia e na milésima, por maior que a
    /// trilha fique. Cursor que não se lê vale como o começo.
    /// </summary>
    public async Task<AuditSlice> ReadAsync(AuditQuery query, string? cursor, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        limit = Math.Clamp(limit, 1, Paging.MaxPageSize);
        if (Filter(query) is not { } entries)
        {
            return new AuditSlice([], null);
        }

        if (AuditCursor.TryRead(cursor, out var at, out var id))
        {
            // Comparação de linha do Postgres: usa o índice por data e não depende de quantas já passaram.
            entries = entries.Where(entry => EF.Functions.LessThan(ValueTuple.Create(entry.OccurredAt, entry.Id), ValueTuple.Create(at, id)));
        }

        var rows = await entries
            .OrderByDescending(entry => entry.OccurredAt)
            .ThenByDescending(entry => entry.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var more = rows.Count > limit;
        if (more)
        {
            rows.RemoveAt(limit);
        }

        return new AuditSlice(await ResponsesAsync(rows, cancellationToken), more ? AuditCursor.Write(rows[^1].OccurredAt, rows[^1].Id) : null);
    }

    /// <summary>
    /// O resumo da trilha consultada. Da empresa inteira (sem registro), olha só um período: o pedido ou os
    /// últimos <see cref="DefaultSummaryWindow"/>, para nunca somar a trilha toda.
    /// </summary>
    public async Task<AuditSummary> SummarizeAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.EntityId is not { Length: > 0 } && query.From is null)
        {
            query = query with { From = timeProvider.GetUtcNow() - DefaultSummaryWindow };
        }

        if (Filter(query) is not { } entries)
        {
            return new AuditSummary(0, [], [], null, null);
        }

        var types = await entries
            .GroupBy(entry => entry.EntityType)
            .Select(group => new { Type = group.Key, Count = group.Count(), First = group.Min(entry => entry.OccurredAt), Last = group.Max(entry => entry.OccurredAt) })
            .ToListAsync(cancellationToken);
        var actors = await entries
            .GroupBy(entry => new { entry.ActorKind, entry.ActorId, entry.Origin })
            .Select(group => new { group.Key.ActorKind, group.Key.ActorId, group.Key.Origin, Name = group.Max(entry => entry.ActorName), Count = group.Count() })
            .OrderByDescending(actor => actor.Count)
            .Take(MaxActors)
            .ToListAsync(cancellationToken);

        return new AuditSummary(
            types.Sum(type => type.Count),
            [.. types.OrderByDescending(type => type.Count).Select(type => new AuditTypeCount(type.Type, type.Count))],
            [.. actors.Select(actor => new AuditActorCount(new AuditActorResponse(actor.ActorKind, actor.ActorId, actor.Name, actor.Origin), actor.Count))],
            types.Count == 0 ? null : types.Min(type => type.First),
            types.Count == 0 ? null : types.Max(type => type.Last));
    }

    private const int MaxActors = 50;

    /// <summary>A trilha da empresa com os filtros da consulta; nulo sem empresa no escopo.</summary>
    private IQueryable<AuditEntry>? Filter(AuditQuery query)
    {
        // Sem empresa no escopo não há o que mostrar: a trilha nunca cruza empresas.
        if (tenantContext.TenantId is not { } tenantId)
        {
            return null;
        }

        var entries = db.AuditEntries.AsNoTracking().Where(entry => entry.TenantId == tenantId);

        if (query.EntityType is { Length: > 0 } type)
        {
            if (query.EntityId is { Length: > 0 } id)
            {
                // Do registro inteiro: o que é dele, o que pertence a ele e, dos que nascem dentro dele, o nascer e o sair.
                entries = query.WholeRecord
                    ? entries.Where(AuditReferences.Either(
                        entry => (entry.RootType == type && entry.RootId == id) || (entry.EntityType == type && entry.EntityId == id),
                        _references?.ListedIn(type, id)))
                    : entries.Where(entry => entry.EntityType == type && entry.EntityId == id);
            }
            else
            {
                entries = entries.Where(entry => entry.EntityType == type);
            }
        }

        if (query.PartTypes is { Count: > 0 } parts)
        {
            entries = entries.Where(entry => parts.Contains(entry.EntityType));
        }

        if (query.ActorId is { } actorId)
        {
            entries = entries.Where(entry => entry.ActorId == actorId);
        }

        if (query.ActorKind is { Length: > 0 } actorKind)
        {
            entries = entries.Where(entry => entry.ActorKind == actorKind);
        }

        if (query.Operation is { } operation)
        {
            entries = entries.Where(entry => entry.Operation == operation);
        }

        if (query.From is { } from)
        {
            entries = entries.Where(entry => entry.OccurredAt >= from);
        }

        if (query.To is { } to)
        {
            entries = entries.Where(entry => entry.OccurredAt < to);
        }

        if (query.Field is { Length: > 0 } field)
        {
            var contained = JsonSerializer.Serialize(new[] { new { field } });
            entries = entries.Where(entry => EF.Functions.JsonContains(entry.Changes, contained));
        }

        if (query.Search?.Trim() is { Length: > 0 } search)
        {
            var pattern = "%" + search.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal) + "%";
            entries = entries.Where(entry =>
                (entry.EntityLabel != null && EF.Functions.ILike(entry.EntityLabel, pattern, @"\"))
                || (entry.ActorName != null && EF.Functions.ILike(entry.ActorName, pattern, @"\")));
        }

        return entries;
    }

    private static AuditEntryResponse ToResponse(AuditEntry entry) => new(
        entry.Id,
        entry.OccurredAt,
        entry.BatchId,
        entry.Operation,
        entry.Action,
        entry.EntityType,
        entry.EntityId,
        entry.RootType,
        entry.RootId,
        Changes(entry.Changes),
        entry.Details is null ? null : JsonDocument.Parse(entry.Details).RootElement.Clone(),
        entry.Reason,
        new AuditActorResponse(entry.ActorKind, entry.ActorId, entry.ActorName, entry.Origin))
    {
        EntityLabel = entry.EntityLabel,
    };

    private static List<AuditChangeResponse> Changes(string json)
    {
        using var document = JsonDocument.Parse(json);
        var changes = new List<AuditChangeResponse>(document.RootElement.GetArrayLength());
        foreach (var item in document.RootElement.EnumerateArray())
        {
            changes.Add(new AuditChangeResponse(
                item.GetProperty("field").GetString()!,
                Value(item, "before"),
                Value(item, "after"),
                Flag(item, "masked"),
                Flag(item, "truncated")));
        }

        return changes;
    }

    private static JsonElement? Value(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.Clone() : null;

    private static bool Flag(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}

/// <summary>O ponto da trilha em que uma fatia parou: o instante e o id da última linha, opacos para a tela.</summary>
internal static class AuditCursor
{
    public static string Write(DateTimeOffset at, Guid id) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{at.UtcTicks}-{id:N}");

    public static bool TryRead(string? cursor, out DateTimeOffset at, out Guid id)
    {
        at = default;
        id = default;
        if (cursor is not { Length: > 0 } || cursor.Split('-') is not [var ticks, var guid])
        {
            return false;
        }

        if (!long.TryParse(ticks, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            || parsed > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(guid, "N", out id))
        {
            return false;
        }

        at = new DateTimeOffset(parsed, TimeSpan.Zero);
        return true;
    }
}
