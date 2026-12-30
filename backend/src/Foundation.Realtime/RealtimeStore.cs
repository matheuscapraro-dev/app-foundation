using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Identity;

namespace Foundation.Realtime;

/// <summary>
/// O stream das telas em cima do Postgres do app: um registro por evento, numerado por empresa, e um
/// NOTIFY para acordar as instâncias da API que têm telas dessa empresa conectadas.
/// </summary>
internal sealed class RealtimeStore<TContext>(
    TContext db,
    ITenantContext tenantContext,
    RealtimeHub hub,
    TimeProvider timeProvider) : IRealtimePublisher, IRealtimeFeed, IRealtimeCursor
    where TContext : DbContext
{
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public Task PublishAsync<TPayload>(
        string type,
        TPayload payload,
        string? requiredPermission,
        CancellationToken cancellationToken) =>
        AppendAsync(ScopeTenant(), type, payload, requiredPermission, recipientId: null, cancellationToken);

    public Task PublishToUserAsync<TPayload>(
        Guid recipientId,
        string type,
        TPayload payload,
        CancellationToken cancellationToken) =>
        AppendAsync(ScopeTenant(), type, payload, requiredPermission: null, recipientId, cancellationToken);

    public Task PublishToUserInTenantAsync<TPayload>(
        Guid tenantId,
        Guid recipientId,
        string type,
        TPayload payload,
        CancellationToken cancellationToken) =>
        AppendAsync(tenantId, type, payload, requiredPermission: null, recipientId, cancellationToken);

    public Task PublishInTenantAsync<TPayload>(
        Guid tenantId,
        string type,
        TPayload payload,
        string? requiredPermission,
        CancellationToken cancellationToken) =>
        AppendAsync(tenantId, type, payload, requiredPermission, recipientId: null, cancellationToken);

    private Guid ScopeTenant() =>
        tenantContext.TenantId
        ?? throw new InvalidOperationException("Publicar no stream exige uma empresa definida no escopo.");

    private async Task AppendAsync<TPayload>(
        Guid tenantId,
        string type,
        TPayload payload,
        string? requiredPermission,
        Guid? recipientId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        if (type.Length > StreamEvent.MaxTypeLength || requiredPermission?.Length > StreamEvent.MaxPermissionLength)
        {
            throw new ArgumentException("Nome do evento ou permissão longos demais para o stream.", nameof(type));
        }

        var json = JsonSerializer.Serialize(payload, PayloadJson);
        var now = timeProvider.GetUtcNow();
        var notification = tenantId.ToString("N");

        // Um comando só: reserva o próximo seq (a linha do cursor fica travada até o commit, então
        // os eventos de uma empresa entram em fila e a numeração não tem buraco nem inversão),
        // grava o evento e deixa o aviso agendado. O NOTIFY só é entregue se a transação confirmar.
        await db.Database.ExecuteSqlAsync(
            $"""
            WITH next AS (
                INSERT INTO stream_cursors (tenant_id, last_seq)
                VALUES ({tenantId}, 1)
                ON CONFLICT (tenant_id) DO UPDATE SET last_seq = stream_cursors.last_seq + 1
                RETURNING last_seq
            ), inserted AS (
                INSERT INTO stream_events (tenant_id, seq, type, payload, permission, recipient_id, occurred_at)
                SELECT {tenantId}, last_seq, {type}::varchar, {json}::jsonb, {requiredPermission}::varchar, {recipientId}::uuid, {now}
                FROM next
                RETURNING seq
            )
            SELECT pg_notify({RealtimeChannel.Name}, {notification}) FROM inserted
            """,
            cancellationToken);

        RealtimeTelemetry.EventsPublished.Add(1, new KeyValuePair<string, object?>("type", type));
    }

    public async Task<long> GetLastSeqAsync(Guid tenantId, CancellationToken cancellationToken) =>
        await db.Set<StreamCursor>()
            .AsNoTracking()
            .Where(cursor => cursor.TenantId == tenantId)
            .Select(cursor => (long?)cursor.LastSeq)
            .FirstOrDefaultAsync(cancellationToken) ?? 0;

    public async Task<RealtimeWindow> GetWindowAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        // O último seq primeiro: se um evento entrar entre as duas consultas, a janela fica
        // conservadora (quem lê em seguida ainda recebe o evento), nunca otimista.
        var lastSeq = await GetLastSeqAsync(tenantId, cancellationToken);
        var oldestSeq = await db.Set<StreamEvent>()
            .AsNoTracking()
            .Where(streamEvent => streamEvent.TenantId == tenantId)
            .MinAsync(streamEvent => (long?)streamEvent.Seq, cancellationToken);

        return new RealtimeWindow(oldestSeq, lastSeq);
    }

    public async Task<IReadOnlyList<RealtimeEvent>> ReadAfterAsync(
        Guid tenantId,
        long afterSeq,
        int limit,
        CancellationToken cancellationToken) =>
        await db.Set<StreamEvent>()
            .AsNoTracking()
            .Where(streamEvent => streamEvent.TenantId == tenantId && streamEvent.Seq > afterSeq)
            .OrderBy(streamEvent => streamEvent.Seq)
            .Take(limit)
            .Select(streamEvent => new RealtimeEvent(
                streamEvent.Seq,
                streamEvent.Type,
                streamEvent.Payload,
                streamEvent.Permission,
                streamEvent.RecipientId))
            .ToListAsync(cancellationToken);

    public IRealtimeSubscription Subscribe(Guid tenantId) => hub.Subscribe(tenantId);

    /// <summary>Apaga os eventos anteriores a <paramref name="before"/>, de todas as empresas. O cursor fica.</summary>
    public Task<int> PruneAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        db.Set<StreamEvent>()
            .Where(streamEvent => streamEvent.OccurredAt < before)
            .ExecuteDeleteAsync(cancellationToken);
}
