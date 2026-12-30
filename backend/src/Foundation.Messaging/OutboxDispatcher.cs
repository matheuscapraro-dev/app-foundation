using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Messaging;

/// <summary>Despachante da outbox (seção <c>Messaging:Outbox</c>).</summary>
public sealed class OutboxOptions
{
    /// <summary>De quanto em quanto tempo procura mensagens novas quando a fila está vazia.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    public int BatchSize { get; set; } = 50;

    /// <summary>Quanto tempo uma instância tem para publicar uma mensagem que tomou.</summary>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Espera máxima entre tentativas de uma mensagem que o barramento não aceitou.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Por quanto tempo uma mensagem publicada fica na tabela (para investigar), antes de apagar.</summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);
}

/// <summary>
/// Publica o que está na outbox. Cada mensagem é tomada com uma concessão gravada no banco (atualização
/// condicional), então várias instâncias podem rodar sem publicar a mesma duas vezes; e se publicarem, o
/// barramento descarta pelo id. Falha não some: a mensagem fica com o erro e volta com espera crescente,
/// e a idade da mais antiga aparece na métrica <c>foundation.messaging.outbox.oldest_age</c>.
/// </summary>
internal sealed partial class OutboxDispatcher<TContext>(
    IServiceScopeFactory scopes,
    IEventPublisher publisher,
    StreamReadiness readiness,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcher<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private DateTimeOffset _nextCleanup = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Publicar antes de o stream existir daria "sem resposta" e uma espera à toa.
        await readiness.Ready.WaitAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var published = 0;
            try
            {
                published = await DispatchOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogLoopFailed(exception);
            }

            // Lote cheio: provavelmente há mais esperando, segue sem dormir.
            if (published < options.Value.BatchSize)
            {
                await Task.Delay(options.Value.PollInterval, timeProvider, stoppingToken);
            }
        }
    }

    /// <summary>Uma rodada: toma, publica e marca até um lote. Devolve quantas publicou.</summary>
    internal async Task<int> DispatchOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var outbox = db.Set<OutboxEntry>();
        var now = timeProvider.GetUtcNow();
        var settings = options.Value;

        var candidates = await outbox.AsNoTracking()
            .Where(entry => entry.PublishedAt == null && entry.NextAttemptAt <= now && (entry.LeaseUntil == null || entry.LeaseUntil < now))
            .OrderBy(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Id)
            .Select(entry => entry.Id)
            .Take(settings.BatchSize)
            .ToListAsync(cancellationToken);

        var published = 0;
        foreach (var id in candidates)
        {
            var leaseUntil = now + settings.LeaseDuration;
            var claimed = await outbox
                .Where(entry => entry.Id == id && entry.PublishedAt == null && (entry.LeaseUntil == null || entry.LeaseUntil < now))
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.LeaseUntil, leaseUntil), cancellationToken);
            if (claimed == 0)
            {
                continue;
            }

            var entry = await outbox.AsNoTracking().FirstAsync(candidate => candidate.Id == id, cancellationToken);
            using var logScope = logger.BeginScope(new Dictionary<string, object?>
            {
                ["message_id"] = entry.Id,
                ["message_type"] = entry.Type,
                ["tenant_id"] = entry.TenantId,
            });
            try
            {
                var receipt = await publisher.PublishAsync(CloudEvent.Parse(System.Text.Encoding.UTF8.GetBytes(entry.Payload)), entry.Subject, cancellationToken);
                var publishedAt = timeProvider.GetUtcNow();
                var sequence = (long)receipt.Sequence;
                await outbox.Where(candidate => candidate.Id == id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(candidate => candidate.PublishedAt, publishedAt)
                            .SetProperty(candidate => candidate.LeaseUntil, (DateTimeOffset?)null)
                            .SetProperty(candidate => candidate.Attempts, candidate => candidate.Attempts + 1)
                            .SetProperty(candidate => candidate.Stream, receipt.Stream)
                            .SetProperty(candidate => candidate.Sequence, sequence),
                        cancellationToken);
                MessagingTelemetry.PublishLag.Record(
                    Math.Max(0, (publishedAt - entry.CreatedAt).TotalSeconds),
                    MessagingTelemetry.Tag(MessagingTelemetry.Tags.Type, entry.Type));
                published++;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var attempts = entry.Attempts + 1;
                var wait = TimeSpan.FromSeconds(Math.Min(settings.MaxRetryDelay.TotalSeconds, Math.Pow(2, Math.Min(attempts, 20))));
                var error = Truncate($"{exception.GetType().Name}: {exception.Message}", OutboxEntry.MaxErrorLength);
                var nextAttempt = timeProvider.GetUtcNow() + wait;
                await outbox.Where(candidate => candidate.Id == id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(candidate => candidate.Attempts, attempts)
                            .SetProperty(candidate => candidate.NextAttemptAt, nextAttempt)
                            .SetProperty(candidate => candidate.LastError, error)
                            .SetProperty(candidate => candidate.LeaseUntil, (DateTimeOffset?)null),
                        CancellationToken.None);
                LogPublishFailed(exception, entry.Type, entry.Id, attempts, wait.TotalSeconds);

                // O barramento recusou: provavelmente recusa as próximas também. Para a rodada, sem martelar,
                // e as seguintes saem na ordem quando ele voltar.
                break;
            }
        }

        await RecordStateAsync(outbox, cancellationToken);
        await CleanupAsync(outbox, cancellationToken);
        return published;
    }

    /// <summary>Pendentes, com falha e a idade da mais antiga, por tipo: um índice parcial cobre a consulta.</summary>
    private async Task RecordStateAsync(DbSet<OutboxEntry> outbox, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var pending = await outbox.AsNoTracking()
            .Where(entry => entry.PublishedAt == null)
            .GroupBy(entry => entry.Type)
            .Select(group => new
            {
                Type = group.Key,
                Pending = group.LongCount(),
                Failing = group.LongCount(entry => entry.Attempts > 0),
                Oldest = group.Min(entry => entry.CreatedAt),
            })
            .ToListAsync(cancellationToken);

        OutboxState.Record(
            typeof(TContext).Name,
            [.. pending.Select(row => new OutboxState.Entry(typeof(TContext).Name, row.Type, row.Pending, row.Failing, Math.Max(0, (now - row.Oldest).TotalSeconds)))]);
    }

    private async Task CleanupAsync(DbSet<OutboxEntry> outbox, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (now < _nextCleanup)
        {
            return;
        }

        _nextCleanup = now + CleanupInterval;
        var before = now - options.Value.Retention;
        var removed = await outbox.Where(entry => entry.PublishedAt != null && entry.PublishedAt < before).ExecuteDeleteAsync(cancellationToken);
        if (removed > 0)
        {
            LogCleaned(removed);
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    [LoggerMessage(EventId = 9200, Level = LogLevel.Error, Message = "Outbox: {Type} ({MessageId}) não foi publicada (tentativa {Attempts}); nova tentativa em {WaitSeconds} s")]
    private partial void LogPublishFailed(Exception exception, string type, Guid messageId, int attempts, double waitSeconds);

    [LoggerMessage(EventId = 9201, Level = LogLevel.Error, Message = "Outbox: a rodada do despachante falhou; tenta de novo no próximo intervalo")]
    private partial void LogLoopFailed(Exception exception);

    [LoggerMessage(EventId = 9202, Level = LogLevel.Information, Message = "Outbox: {Removed} mensagens publicadas antigas apagadas")]
    private partial void LogCleaned(int removed);
}
