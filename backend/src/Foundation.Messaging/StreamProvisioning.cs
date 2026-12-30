using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using Foundation.Contracts;

namespace Foundation.Messaging;

/// <summary>Cria e atualiza streams a partir das definições do catálogo (<c>streams.json</c>).</summary>
public sealed class StreamProvisioner(INatsConnection connection, IOptions<MessagingOptions> options)
{
    /// <summary>Os streams que o app mantém: os dele e os da plataforma (a fila de falhas).</summary>
    public IReadOnlyList<StreamDefinition> OwnStreams =>
        [.. ContractCatalog.StreamsOwnedBy(options.Value.App), .. ContractCatalog.StreamsOwnedBy("platform")];

    public async Task EnsureAsync(IEnumerable<StreamDefinition> definitions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var jetStream = new NatsJSContext(connection);
        foreach (var definition in definitions)
        {
            await jetStream.CreateOrUpdateStreamAsync(ToConfig(definition, options.Value.StreamReplicas), cancellationToken);
        }
    }

    internal static StreamConfig ToConfig(StreamDefinition definition, int replicas) => new(definition.Name, [.. definition.Subjects])
    {
        Retention = definition.Retention switch
        {
            "workqueue" => StreamConfigRetention.Workqueue,
            "limits" => StreamConfigRetention.Limits,
            _ => throw new InvalidOperationException($"Retenção desconhecida no stream {definition.Name}: {definition.Retention}."),
        },
        Storage = StreamConfigStorage.File,
        Discard = StreamConfigDiscard.Old,
        MaxAge = TimeSpan.FromDays(definition.MaxAgeDays),
        MaxBytes = definition.MaxBytesMb * 1024L * 1024L,
        DuplicateWindow = TimeSpan.FromMinutes(definition.DuplicateWindowMinutes),
        NumReplicas = replicas,
    };
}

/// <summary>
/// Garante os streams do app na subida. Com o NATS fora do ar, tenta de novo com espera crescente e
/// registra erro a cada falha: o app sobe (a prontidão do NATS já aparece em <c>/health/ready</c>), e
/// os streams aparecem assim que o barramento voltar.
/// </summary>
internal sealed partial class StreamProvisioningService(
    StreamProvisioner provisioner,
    StreamReadiness readiness,
    IOptions<MessagingOptions> options,
    TimeProvider timeProvider,
    ILogger<StreamProvisioningService> logger) : BackgroundService
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.ProvisionStreams)
        {
            readiness.MarkReady();
            return;
        }

        var streams = provisioner.OwnStreams;
        var names = string.Join(", ", streams.Select(stream => stream.Name));
        var delay = TimeSpan.FromSeconds(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await provisioner.EnsureAsync(streams, stoppingToken);
                LogReady(names);

                readiness.MarkReady();
                return;
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception, delay.TotalSeconds);
                await Task.Delay(delay, timeProvider, stoppingToken);
                delay = delay * 2 < MaxDelay ? delay * 2 : MaxDelay;
            }
        }
    }

    [LoggerMessage(EventId = 9000, Level = LogLevel.Information, Message = "Streams do barramento prontos: {Streams}")]
    private partial void LogReady(string streams);

    [LoggerMessage(EventId = 9001, Level = LogLevel.Error, Message = "Não foi possível criar ou atualizar os streams; nova tentativa em {DelaySeconds} s")]
    private partial void LogFailed(Exception exception, double delaySeconds);
}

/// <summary>Concluída quando os streams do app existem. Os consumidores esperam por ela antes de assinar.</summary>
public sealed class StreamReadiness
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Ready => _ready.Task;

    internal void MarkReady() => _ready.TrySetResult();
}
