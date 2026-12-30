using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Storage;

namespace Foundation.Files;

/// <summary>
/// Um arquivo saiu do banco: os bytes saem do storage depois, no worker. Se o storage estiver fora,
/// a entrega do evento tenta de novo; apagar o que já não existe não faz nada (idempotente).
/// </summary>
internal sealed class StoredFileCleaner(IBlobStore storage) : IDomainEventHandler<FileDeleted>
{
    public Task Handle(FileDeleted domainEvent, CancellationToken cancellationToken) =>
        BlobKey.TryParse(domainEvent.Key, out var key)
            ? storage.DeleteAsync(key, cancellationToken)
            : Task.CompletedTask;
}

/// <summary>
/// Limpa o que os envios deixam para trás: arquivos reservados e nunca confirmados (o navegador fechou
/// no meio, a pessoa desistiu), arquivos enviados pela tela que chegaram mas nada usa (o print colado
/// numa nota que não foi salva) e os registros de envios recusados. Os bytes saem do storage antes do
/// registro, então uma falha no meio só faz a próxima passada tentar de novo.
/// </summary>
public sealed class FileJanitor<TContext>(
    TContext db,
    IBlobStore storage,
    IFilePolicies policies,
    IEnumerable<IStoredFileUsage> usages,
    IOptions<FilesOptions> options,
    TimeProvider timeProvider)
    where TContext : DbContext, IFilesDbContext
{
    /// <summary>Por passada, para uma limpeza grande não segurar o banco nem o storage.</summary>
    private const int BatchSize = 200;

    /// <summary>Quanto o registro de um envio recusado fica, para investigação.</summary>
    private static readonly TimeSpan RejectedRetention = TimeSpan.FromDays(1);

    /// <returns>Quantos registros saíram.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        // De todas as empresas: a limpeza não é feita em nome de ninguém.
        var files = db.StoredFiles.IgnoreQueryFilters([QueryFilters.Tenant]);
        var abandoned = await files
            .Where(file => file.Status == StoredFileStatus.Pending && file.PendingUntil < now)
            .OrderBy(file => file.PendingUntil)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        // Arquivo de um uso enviado pela tela, disponível, que nenhum uso registrado devolve: a pessoa
        // enviou e não salvou.
        var uploadable = policies.All.Select(policy => policy.Purpose).ToList();
        if (uploadable.Count > 0)
        {
            var unusedCutoff = now - options.Value.UnusedLifetime;
            var unused = files.Where(file => uploadable.Contains(file.Purpose)
                && file.Status == StoredFileStatus.Available
                && file.AvailableAt < unusedCutoff);
            foreach (var usage in usages)
            {
                var used = usage.UsedFileIds();
                unused = unused.Where(file => !used.Contains(file.Id));
            }

            abandoned.AddRange(await unused.OrderBy(file => file.AvailableAt).Take(BatchSize).ToListAsync(cancellationToken));
        }

        foreach (var file in abandoned)
        {
            if (BlobKey.TryParse(file.Key, out var key))
            {
                await storage.DeleteAsync(key, cancellationToken);
            }
        }

        db.StoredFiles.RemoveRange(abandoned);
        await db.SaveChangesAsync(cancellationToken);

        var rejectedCutoff = now - RejectedRetention;
        var rejected = await files
            .Where(file => file.Status == StoredFileStatus.Rejected && file.UpdatedAt < rejectedCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        return abandoned.Count + rejected;
    }
}

/// <summary>Roda o <see cref="FileJanitor{TContext}"/> de tempos em tempos, no worker.</summary>
internal sealed partial class FileJanitorService<TContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<FileJanitorService<TContext>> logger) : BackgroundService
    where TContext : DbContext, IFilesDbContext
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        try
        {
            do
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var removed = await scope.ServiceProvider.GetRequiredService<FileJanitor<TContext>>().RunAsync(stoppingToken);
                    if (removed > 0)
                    {
                        LogCleaned(removed);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Encerramento normal da aplicação.
        }
    }

    [LoggerMessage(EventId = 2610, Level = LogLevel.Information, Message = "Limpeza de arquivos: {Removed} envios abandonados, sem uso ou recusados apagados")]
    private partial void LogCleaned(int removed);

    [LoggerMessage(EventId = 2611, Level = LogLevel.Error, Message = "Falha na limpeza de arquivos")]
    private partial void LogFailed(Exception exception);
}
