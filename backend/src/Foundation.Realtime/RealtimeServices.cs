using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Persistence;

namespace Foundation.Realtime;

/// <summary>Métricas do stream. Entram pelo <c>Foundation.*</c> da telemetria da plataforma.</summary>
public static class RealtimeTelemetry
{
    public const string Name = "Foundation.Realtime";

    private static readonly Meter Meter = new(Name);

    internal static readonly Counter<long> EventsPublished =
        Meter.CreateCounter<long>("foundation.realtime.published", description: "Eventos gravados no stream das telas, por tipo.");

    internal static readonly UpDownCounter<long> Connections =
        Meter.CreateUpDownCounter<long>("foundation.realtime.connections", description: "Conexões abertas no stream nesta instância.");
}

/// <summary>
/// Acorda as telas conectadas a ESTA instância quando qualquer instância (API ou worker) publica um
/// evento. É o que permite escalar a API para várias instâncias sem um serviço de mensageria: o
/// banco já é o ponto em comum. Se a escuta cair, ao voltar acorda todo mundo; e as conexões ainda
/// conferem o banco a cada sinal de vida, então um aviso perdido vira atraso, não perda. Pelo mesmo
/// canal as instâncias contam umas às outras quem está com cada registro aberto (<see cref="PresenceBoard"/>).
/// </summary>
internal sealed class RealtimeListener(PostgresListener listener, RealtimeHub hub, PresenceBoard presence) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        listener.RunAsync(
            RealtimeChannel.Name,
            payload =>
            {
                if (Guid.TryParseExact(payload, "N", out var tenantId))
                {
                    hub.Signal(tenantId);
                }
                else if (PresenceSignal.TryParse(payload) is { } signal)
                {
                    presence.Apply(signal);
                }
            },
            hub.SignalAll,
            stoppingToken);
}

/// <summary>O canal do NOTIFY do stream: um banco por app, então o nome não colide com o de outro app.</summary>
internal static class RealtimeChannel
{
    public const string Name = "foundation_realtime";
}

/// <summary>Apaga, de tempos em tempos, os eventos que passaram do prazo de retomada (<see cref="RealtimeOptions.Retention"/>).</summary>
internal sealed partial class RealtimePruner<TContext>(
    IServiceScopeFactory scopes,
    IOptions<RealtimeOptions> options,
    TimeProvider timeProvider,
    ILogger<RealtimePruner<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PruneInterval, timeProvider);
        do
        {
            try
            {
                await PruneOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Uma limpeza que falha tenta de novo na próxima volta; o serviço não pode morrer.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogPruneFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> PruneOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<RealtimeStore<TContext>>();
        var removed = await store.PruneAsync(timeProvider.GetUtcNow() - options.Value.Retention, cancellationToken);
        if (removed > 0)
        {
            LogPruned(removed);
        }

        return removed;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Stream: {Count} eventos antigos apagados")]
    private partial void LogPruned(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stream: a limpeza dos eventos antigos falhou")]
    private partial void LogPruneFailed(Exception exception);
}
