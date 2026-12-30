using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Persistence;

public sealed class DomainEventOutboxOptions
{
    /// <summary>Seção padrão da configuração (<c>Outbox:Enabled</c>, <c>Outbox:BatchSize</c>...).</summary>
    public const string SectionName = "Outbox";

    /// <summary>Desligue em instâncias que só devem servir HTTP, deixando o processamento para outras.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Canal de NOTIFY do gatilho da tabela (<see cref="PostgresNotify.CreateInsertNotifyTrigger"/>). Sem
    /// canal, a entrega espera o <see cref="PollingInterval"/>.
    /// </summary>
    public string? NotificationChannel { get; set; }

    [Range(typeof(TimeSpan), "00:00:00.050", "01:00:00")]
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(2);

    [Range(1, 1000)]
    public int BatchSize { get; set; } = 50;

    /// <summary>Depois disso a mensagem fica parada com o último erro, para análise manual.</summary>
    [Range(1, 100)]
    public int MaxAttempts { get; set; } = 8;
}

/// <summary>
/// Lê eventos pendentes da outbox e os entrega aos <see cref="IDomainEventHandler{TEvent}"/>. Usa FOR
/// UPDATE SKIP LOCKED, então várias instâncias podem rodar em paralelo sem entregar o mesmo lote duas
/// vezes. A garantia é "pelo menos uma vez": se o processo cair entre entregar e confirmar, o evento é
/// reentregue. Handlers precisam ser idempotentes. Cada evento roda num escopo próprio, com a empresa
/// de origem já definida no <see cref="ITenantContext"/>.
/// </summary>
public sealed partial class DomainEventOutboxProcessor<TContext>(
    IServiceScopeFactory scopeFactory,
    DomainEventRegistry registry,
    PostgresListener listener,
    IOptions<DomainEventOutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<DomainEventOutboxProcessor<TContext>> logger)
    : NotifiedBatchProcessor(listener, options.Value.NotificationChannel, timeProvider, logger)
    where TContext : DbContext
{
    private readonly DomainEventOutboxOptions _options = options.Value;

    protected override bool Enabled => _options.Enabled;

    protected override TimeSpan PollingInterval => _options.PollingInterval;

    protected override int BatchSize => _options.BatchSize;

    protected override async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var now = Clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var messages = await db.Set<OutboxMessage>()
            .FromSql($"""
                SELECT * FROM outbox_messages
                WHERE processed_at IS NULL
                  AND attempts < {_options.MaxAttempts}
                  AND (next_attempt_at IS NULL OR next_attempt_at <= {now})
                ORDER BY occurred_at, id
                LIMIT {_options.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            await DeliverAsync(message, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return messages.Count;
    }

    private async Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        using var activity = PersistenceTelemetry.ActivitySource.StartActivity(
            $"outbox {message.Type}",
            ActivityKind.Consumer,
            message.TraceParent);
        activity?.SetTag("messaging.message.id", message.Id);
        activity?.SetTag(PersistenceTelemetry.TenantTag, message.TenantId);

        try
        {
            var eventType = registry.TypeOf(message.Type)
                ?? throw new InvalidOperationException($"Evento desconhecido na outbox: '{message.Type}'.");
            var domainEvent = (IDomainEvent?)JsonSerializer.Deserialize(message.Content, eventType, OutboxJson.Options)
                ?? throw new InvalidOperationException($"Conteúdo vazio para o evento '{message.Type}'.");

            await using var scope = scopeFactory.CreateAsyncScope();
            if (message.TenantId is { } tenantId)
            {
                scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenantId);
            }

            // Quem trata sabe quem causou: a reação a um agente ou a outro app sai em nome dele; a reação
            // ao que a pessoa fez na tela é do sistema, com a pessoa como causa (ActorStamp.AsCause).
            if (message.Actor is { } causedBy
                && JsonSerializer.Deserialize<ActorStamp>(causedBy, OutboxJson.Options) is { } stamp)
            {
                scope.ServiceProvider.GetService<ActorScope>()?.Assume(stamp.AsCause());
            }

            await DomainEventDispatcher.DispatchAsync(scope.ServiceProvider, domainEvent, cancellationToken);

            var deliveredAt = Clock.GetUtcNow();
            message.MarkProcessed(deliveredAt);
            PersistenceTelemetry.OutboxMessagesProcessed.Add(1, new KeyValuePair<string, object?>("result", "success"));
            PersistenceTelemetry.OutboxDeliveryLag.Record((deliveredAt - message.OccurredAt).TotalSeconds);
        }
#pragma warning disable CA1031 // A falha de um evento fica registrada nele e não impede os outros do lote.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            message.MarkFailed(exception.Message, Clock.GetUtcNow());
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
            PersistenceTelemetry.OutboxMessagesProcessed.Add(1, new KeyValuePair<string, object?>("result", "failure"));
            LogDeliveryFailed(logger, exception, message.Type, message.Id, message.Attempts, _options.MaxAttempts);
        }
    }

    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Error,
        Message = "Falha ao entregar o evento {EventType} ({MessageId}), tentativa {Attempt} de {MaxAttempts}")]
    private static partial void LogDeliveryFailed(
        ILogger logger,
        Exception exception,
        string eventType,
        Guid messageId,
        int attempt,
        int maxAttempts);
}
