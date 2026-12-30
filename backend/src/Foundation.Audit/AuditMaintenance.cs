using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;

namespace Foundation.Audit;

/// <summary>O cuidado com a tabela da trilha, no worker (seção <c>Audit:Maintenance</c>).</summary>
public sealed class AuditMaintenanceOptions
{
    public const string SectionName = AuditOptions.SectionName + ":Maintenance";

    /// <summary>
    /// Por quantos dias uma linha fica guardada. Vazio (o padrão), a trilha não tem prazo e nada sai. O mínimo
    /// de 30 dias evita que um número errado na configuração apague a trilha inteira.
    /// </summary>
    [Range(30, 3650)]
    public int? RetentionDays { get; set; }

    /// <summary>De quanto em quanto tempo mede a tabela e, com prazo, tira o que venceu.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(1);
}

/// <summary>Quanto a trilha ocupa.</summary>
/// <param name="Rows">Quantas linhas, pela estatística do Postgres (aproximado: contar leria a tabela inteira).</param>
/// <param name="Bytes">O tamanho em disco, com os índices e os textos longos.</param>
public sealed record AuditSize(long Rows, long Bytes);

/// <summary>
/// Mede a trilha e tira dela o que passou do prazo, de todas as empresas. É a única saída de linhas da
/// tabela: o interceptor recusa qualquer outra.
/// </summary>
public sealed class AuditKeeper(IAuditDbContext db, IOptions<AuditMaintenanceOptions> options, TimeProvider timeProvider)
{
    /// <summary>Por gravação, para uma limpeza grande não segurar o banco.</summary>
    internal const int BatchSize = 5_000;

    private DbContext Context => db as DbContext
        ?? throw new InvalidOperationException("Audit: o IAuditDbContext precisa ser um DbContext.");

    /// <summary>O tamanho de agora; nulo quando a tabela ainda não existe.</summary>
    public async Task<AuditSize?> MeasureAsync(CancellationToken cancellationToken)
    {
        var table = Context.Model.FindEntityType(typeof(AuditEntry))?.GetSchemaQualifiedTableName()
            ?? throw new InvalidOperationException("Audit: a tabela não está no modelo; chame modelBuilder.AddFoundationAudit().");
        return await Context.Database.SqlQuery<AuditSize>(
            $"""
            SELECT n_live_tup AS rows, pg_total_relation_size(relid) AS bytes
            FROM pg_stat_user_tables WHERE relid = to_regclass({table})
            """).SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Tira as linhas mais velhas que <see cref="AuditMaintenanceOptions.RetentionDays"/>, em lotes.</summary>
    /// <returns>Quantas saíram; zero sem prazo.</returns>
    public async Task<int> PruneAsync(CancellationToken cancellationToken)
    {
        if (options.Value.RetentionDays is not { } days)
        {
            return 0;
        }

        var cutoff = timeProvider.GetUtcNow().AddDays(-days);
        var total = 0;
        int removed;
        do
        {
            // De todas as empresas: a limpeza não é feita em nome de ninguém.
            var expired = db.AuditEntries.IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(entry => entry.OccurredAt < cutoff)
                .OrderBy(entry => entry.OccurredAt)
                .Select(entry => entry.Id)
                .Take(BatchSize);
            removed = await db.AuditEntries.IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(entry => expired.Contains(entry.Id))
                .ExecuteDeleteAsync(cancellationToken);
            total += removed;
        }
        while (removed == BatchSize);

        return total;
    }
}

/// <summary>
/// Roda o <see cref="AuditKeeper"/> de tempos em tempos, no worker, e publica o tamanho da trilha
/// (<c>foundation.audit.rows</c> e <c>foundation.audit.size</c>). Em mais de uma instância não faz mal: medir não muda
/// nada, e a linha que uma tirou a outra não acha.
/// </summary>
internal sealed partial class AuditMaintenance(
    IServiceScopeFactory scopeFactory,
    IOptions<AuditMaintenanceOptions> options,
    TimeProvider timeProvider,
    ILogger<AuditMaintenance> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Interval, timeProvider);
        try
        {
            do
            {
                try
                {
                    await RunAsync(stoppingToken);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    // O banco fora do ar não derruba o worker: a próxima volta tenta de novo.
                    LogFailed(exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Encerramento normal.
        }
    }

    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var keeper = scope.ServiceProvider.GetRequiredService<AuditKeeper>();
        var removed = await keeper.PruneAsync(cancellationToken);
        if (removed > 0)
        {
            AuditTelemetry.Pruned.Add(removed);
            LogPruned(removed, options.Value.RetentionDays);
        }

        AuditTelemetry.Size = await keeper.MeasureAsync(cancellationToken);
    }

    [LoggerMessage(EventId = 2710, Level = LogLevel.Information, Message = "Auditoria: {Removed} linhas com mais de {Days} dias saíram da trilha")]
    private partial void LogPruned(int removed, int? days);

    [LoggerMessage(EventId = 2711, Level = LogLevel.Error, Message = "Falha na manutenção da trilha de auditoria")]
    private partial void LogFailed(Exception exception);
}

/// <summary>As métricas da trilha. O prefixo <c>Foundation.*</c> já entra na telemetria do app.</summary>
internal static class AuditTelemetry
{
    private static readonly Meter Meter = new("Foundation.Audit");

    public static readonly Counter<long> Recorded = Meter.CreateCounter<long>(
        "foundation.audit.recorded", description: "Linhas gravadas na trilha de auditoria.");

    public static readonly Counter<long> Pruned = Meter.CreateCounter<long>(
        "foundation.audit.pruned", description: "Linhas que saíram da trilha de auditoria por prazo.");

    private static AuditSize? _size;

    static AuditTelemetry()
    {
        // Sem medida ainda (ou num processo que não mede), não sai valor nenhum: zero diria que a trilha está vazia.
        Meter.CreateObservableGauge("foundation.audit.rows", () => Observe(size => size.Rows), description: "Linhas na trilha de auditoria (aproximado).");
        Meter.CreateObservableGauge("foundation.audit.size", () => Observe(size => size.Bytes), unit: "By", description: "Tamanho da trilha de auditoria em disco, com os índices.");
    }

    /// <summary>A última medida; nula até a primeira.</summary>
    public static AuditSize? Size
    {
        get => Volatile.Read(ref _size);
        set => Volatile.Write(ref _size, value);
    }

    private static IEnumerable<Measurement<long>> Observe(Func<AuditSize, long> value) =>
        Size is { } size ? [new Measurement<long>(value(size))] : [];
}
