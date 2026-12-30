using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Contracts;

namespace Foundation.Messaging;

/// <summary>Leitura periódica do barramento para as métricas (seção <c>Messaging:BusMetrics</c>).</summary>
public sealed class BusMetricsOptions
{
    /// <summary>De quanto em quanto tempo lê o estado dos consumidores e da fila de falhas.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Mede, do lado de quem publica, quem lê: para cada stream do app, o atraso de cada consumidor
/// (<c>foundation.messaging.consumer.*</c>) e quantas mensagens do app estão na fila de falhas de cada
/// consumidor (<c>foundation.messaging.dead_letters</c>). Rode num processo só (o worker): é leitura do
/// barramento, e duas instâncias só mediriam duas vezes a mesma coisa.
/// </summary>
internal sealed partial class BusMetricsService(
    BusInspector inspector,
    StreamReadiness readiness,
    IOptions<MessagingOptions> messaging,
    IOptions<BusMetricsOptions> options,
    TimeProvider timeProvider,
    ILogger<BusMetricsService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await readiness.Ready.WaitAsync(stoppingToken);
        var failing = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CollectOnceAsync(stoppingToken);
                if (failing)
                {
                    LogRecovered();
                    failing = false;
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                // Sem leitura, sem número: a série some do painel em vez de mostrar um valor velho.
                BusState.Record([], []);
                if (!failing)
                {
                    LogFailed(exception);
                    failing = true;
                }
            }

            await Task.Delay(options.Value.Interval, timeProvider, stoppingToken);
        }
    }

    internal async Task CollectOnceAsync(CancellationToken cancellationToken)
    {
        var streams = ContractCatalog.StreamsOwnedBy(messaging.Value.App);
        var consumers = new List<ConsumerStatus>();
        foreach (var stream in streams)
        {
            consumers.AddRange(await inspector.ConsumersAsync(stream.Name, cancellationToken));
        }

        var deadLetters = await inspector.DeadLettersAsync(streams.SelectMany(stream => stream.Subjects), cancellationToken);
        BusState.Record(consumers, deadLetters);
    }

    [LoggerMessage(EventId = 9300, Level = LogLevel.Warning, Message = "Métricas do barramento: a leitura dos consumidores falhou; tenta de novo no próximo intervalo")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(EventId = 9301, Level = LogLevel.Information, Message = "Métricas do barramento: leitura dos consumidores voltou")]
    private partial void LogRecovered();
}
