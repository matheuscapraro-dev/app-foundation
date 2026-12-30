using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Foundation.Persistence;

/// <summary>
/// O esqueleto de quem processa uma fila guardada no banco (a outbox, webhooks recebidos, envios
/// pendentes): escuta um canal de NOTIFY para começar em milissegundos, consulta de tempos em tempos
/// como rede de segurança (e para as novas tentativas), e processa lotes até esvaziar. Quem herda só
/// diz como processar um lote; o lote cheio significa que provavelmente há mais, e o próximo vem sem
/// esperar. Sem canal (<c>null</c>), só a consulta periódica.
/// </summary>
public abstract partial class NotifiedBatchProcessor(
    PostgresListener listener,
    string? notificationChannel,
    TimeProvider timeProvider,
    ILogger logger) : BackgroundService
{
    // Capacidade 1: vários avisos seguidos viram um só "tem trabalho".
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>O relógio, para quem herda carimbar o que processou.</summary>
    protected TimeProvider Clock { get; } = timeProvider;

    /// <summary>Desligado, o serviço sobe e não faz nada (ex.: a API, quando um worker processa).</summary>
    protected abstract bool Enabled { get; }

    protected abstract TimeSpan PollingInterval { get; }

    protected abstract int BatchSize { get; }

    /// <summary>Processa até <see cref="BatchSize"/> itens pendentes e devolve quantos foram.</summary>
    protected abstract Task<int> ProcessBatchAsync(CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled)
        {
            return;
        }

        var listening = notificationChannel is null
            ? Task.CompletedTask
            : listener.RunAsync(notificationChannel, _ => Wake(), Wake, stoppingToken);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    while (await ProcessBatchAsync(stoppingToken) >= BatchSize)
                    {
                    }
                }
#pragma warning disable CA1031 // Lote que falha não derruba o processo: tenta de novo no próximo ciclo.
                catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogBatchFailed(logger, exception, notificationChannel ?? GetType().Name);
                }

                await WaitForWorkAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Encerramento normal da aplicação.
        }

        await listening;
    }

    private void Wake() => _wake.Writer.TryWrite(true);

    /// <summary>Espera um aviso do banco ou o intervalo de consulta, o que vier primeiro.</summary>
    private async Task WaitForWorkAsync(CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(PollingInterval, Clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);

        try
        {
            await _wake.Reader.WaitToReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // Intervalo de consulta: confere o banco mesmo sem aviso.
        }

        while (_wake.Reader.TryRead(out _))
        {
        }
    }

    [LoggerMessage(EventId = 2000, Level = LogLevel.Error, Message = "Falha ao processar um lote da fila {Channel}")]
    private static partial void LogBatchFailed(ILogger logger, Exception exception, string channel);
}
