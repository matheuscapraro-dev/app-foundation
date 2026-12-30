using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;

namespace Foundation.Search;

public sealed class SearchMaintenanceOptions
{
    public const string SectionName = "Search:Maintenance";

    /// <summary>Desligado, nada roda (a API em produção: quem cuida do índice é o worker).</summary>
    public bool Enabled { get; init; }

    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);

    [Range(typeof(TimeSpan), "00:01:00", "7.00:00:00")]
    public TimeSpan CleanupInterval { get; init; } = TimeSpan.FromHours(1);
}

/// <summary>
/// O que o índice precisa além dos eventos (que refazem cada registro que muda):
/// <list type="bullet">
/// <item>ao subir, liga a parte vetorial se o banco tiver pgvector e indexa o que ainda não está no índice (o que existia antes da busca, ou a tabela apagada);</item>
/// <item>de tempos em tempos, calcula em lote os vetores que faltam (trecho novo, mudado ou de outro modelo);</item>
/// <item>de hora em hora, tira os trechos cujo registro sumiu sem evento (apagado junto com o registro de cima).</item>
/// </list>
/// Rodar em mais de uma instância não faz mal: cada passo é idempotente.
/// </summary>
public sealed partial class SearchMaintenance(
    IServiceScopeFactory scopeFactory,
    ITextEmbedder embedder,
    IOptions<SearchMaintenanceOptions> options,
    IOptions<EmbeddingOptions> embeddingOptions,
    TimeProvider clock,
    ILogger<SearchMaintenance> logger) : BackgroundService
{
    private const int BackfillBatch = 200;

    /// <summary>O máximo que o passo dos vetores fica parado depois de falhas seguidas (chave errada, cota estourada).</summary>
    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(30);

    private int vectorFailures;
    private DateTimeOffset nextVectorAttempt = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        try
        {
            // Banco fora do ar ao subir não derruba o worker: o índice se acerta na próxima subida, e os
            // eventos continuam indexando o que muda.
            await RunStepAsync(async () => { await PrepareAsync(stoppingToken); return 0; }, "preparo", stoppingToken);
            await RunStepAsync(() => BackfillAsync(stoppingToken), "índice inicial", stoppingToken);

            var lastCleanup = clock.GetUtcNow();
            using var timer = new PeriodicTimer(options.Value.Interval, clock);
            do
            {
                if (clock.GetUtcNow() >= nextVectorAttempt)
                {
                    await EmbedStepAsync(stoppingToken);
                }

                if (clock.GetUtcNow() - lastCleanup >= options.Value.CleanupInterval)
                {
                    await RunStepAsync(() => CleanupAsync(stoppingToken), "limpeza", stoppingToken);
                    lastCleanup = clock.GetUtcNow();
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Encerramento normal.
        }
    }

    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SearchSchema>().EnsureAsync(cancellationToken);
    }

    /// <summary>Indexa os registros que ainda não têm trecho, em lotes, uma passada por fonte. Devolve quantos indexou.</summary>
    public async Task<int> BackfillAsync(CancellationToken cancellationToken)
    {
        var indexed = 0;
        IReadOnlyList<string> kinds;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            kinds = [.. scope.ServiceProvider.GetRequiredService<SearchSources>().All.Select(source => source.Kind)];
        }

        foreach (var kind in kinds)
        {
            var after = Guid.Empty;
            while (true)
            {
                List<Guid> pending;
                await using (var scope = scopeFactory.CreateAsyncScope())
                {
                    pending = await MissingAsync(scope.ServiceProvider, kind, after, cancellationToken);
                }

                if (pending.Count == 0)
                {
                    break;
                }

                foreach (var id in pending)
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<SearchIndex>().RefreshAsync(kind, id, cancellationToken);
                    indexed++;
                }

                after = pending[^1];
            }
        }

        if (indexed > 0)
        {
            LogBackfilled(indexed);
        }

        return indexed;
    }

    /// <summary>Calcula os vetores que faltam, um lote por vez, até não sobrar nenhum. Devolve quantos calculou.</summary>
    public async Task<int> EmbedPendingAsync(CancellationToken cancellationToken)
    {
        if (!embedder.IsAvailable)
        {
            return 0;
        }

        var total = 0;
        while (true)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ISearchDbContext>();
            if (!await scope.ServiceProvider.GetRequiredService<SearchSchema>().IsVectorAvailableAsync(cancellationToken))
            {
                return total;
            }

            var model = embedder.Model;
            var batch = await db.SearchChunks
                .IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(chunk => chunk.EmbeddingModel == null || chunk.EmbeddingModel != model)
                .OrderBy(chunk => chunk.IndexedAt)
                .Select(chunk => new { chunk.Id, chunk.Title, chunk.Body, chunk.ContentHash })
                .Take(embeddingOptions.Value.BatchSize)
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                return total;
            }

            // Um lote por unidade de trabalho: só há resumo quando há o que calcular (nada de uma linha a
            // cada volta vazia), e a falha da API sai com um código que diz o porquê.
            using var work = WorkTelemetry.Start(logger, "foundation.search.embed", kind: ActivityKind.Client)
                .With("foundation.search.model", model)
                .With("foundation.search.chunks", batch.Count);
            var max = embeddingOptions.Value.MaxCharacters;
            IReadOnlyList<float[]> vectors;
            try
            {
                vectors = await embedder.EmbedAsync(
                    [.. batch.Select(chunk => Clip($"{chunk.Title}\n{chunk.Body}", max))],
                    cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                work.Failed(EmbeddingErrorCode(exception), exception);
                throw;
            }

            for (var i = 0; i < batch.Count; i++)
            {
                var vector = VectorText.Format(vectors[i]);
                var (id, hash) = (batch[i].Id, batch[i].ContentHash);
                // Só grava se o texto não mudou enquanto o vetor era calculado.
                await db.Database.ExecuteSqlAsync(
                    $"UPDATE search_chunks SET embedding = {vector}::vector, embedding_model = {model} WHERE id = {id} AND content_hash = {hash}",
                    cancellationToken);
            }

            total += batch.Count;
            work.Succeeded();
        }
    }

    /// <summary>O motivo da falha da API de embeddings, curto e estável, para o resumo e o painel.</summary>
    internal static string EmbeddingErrorCode(Exception exception) => exception switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => "embeddings.unauthorized",
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => "embeddings.rate_limited",
        HttpRequestException { StatusCode: { } status } when (int)status >= 500 => "embeddings.unavailable",
        HttpRequestException => "embeddings.http_error",
        OperationCanceledException or TimeoutException => "embeddings.timeout",
        _ => "embeddings.failed",
    };

    /// <summary>Tira os trechos cujo registro sumiu, fonte por fonte. Devolve quantos tirou.</summary>
    public async Task<int> CleanupAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ISearchDbContext>();
        var sources = scope.ServiceProvider.GetRequiredService<SearchSources>();
        var removed = 0;
        foreach (var source in sources.All)
        {
            var kind = source.Kind;
            var ids = source.SourceIds();
            removed += await db.SearchChunks
                .IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(chunk => chunk.Kind == kind && !ids.Contains(chunk.SourceId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        // Um tipo que o app deixou de registrar não volta a ser refeito: os trechos dele saem também.
        var kinds = sources.All.Select(source => source.Kind).ToArray();
        removed += await db.SearchChunks
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(chunk => !kinds.Contains(chunk.Kind))
            .ExecuteDeleteAsync(cancellationToken);
        return removed;
    }

    // Sem filtro de empresa: o worker cuida do índice de todas; cada trecho leva a empresa do registro.
    private static Task<List<Guid>> MissingAsync(IServiceProvider services, string kind, Guid after, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<ISearchDbContext>();
        var chunks = db.SearchChunks.IgnoreQueryFilters([QueryFilters.Tenant]).Where(chunk => chunk.Kind == kind);
        return services.GetRequiredService<SearchSources>().Get(kind).SourceIds()
            .Where(id => id.CompareTo(after) > 0 && !chunks.Any(chunk => chunk.SourceId == id))
            .OrderBy(id => id)
            .Take(BackfillBatch)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Os vetores que faltam. Se a API falha, espera cada vez mais antes de tentar de novo (o intervalo, o
    /// dobro, até <see cref="MaxRetryDelay"/>): chave errada não vira um aviso a cada 30 segundos nem uma
    /// chamada perdida por volta.
    /// </summary>
    private async Task EmbedStepAsync(CancellationToken stoppingToken)
    {
        try
        {
            var count = await EmbedPendingAsync(stoppingToken);
            if (vectorFailures > 0)
            {
                LogVectorsRecovered(vectorFailures);
                vectorFailures = 0;
            }

            if (count > 0)
            {
                LogEmbedded(count, embedder.Model);
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            vectorFailures++;
            var delay = RetryDelay(vectorFailures, options.Value.Interval);
            nextVectorAttempt = clock.GetUtcNow() + delay;
            LogVectorsFailed(exception, vectorFailures, delay);
        }
    }

    /// <summary>Quanto esperar depois de <paramref name="failures"/> falhas seguidas: o intervalo, depois o dobro, até <see cref="MaxRetryDelay"/>.</summary>
    internal static TimeSpan RetryDelay(int failures, TimeSpan interval)
    {
        var factor = Math.Pow(2, Math.Clamp(failures - 1, 0, 20));
        var ticks = Math.Min(interval.Ticks * factor, MaxRetryDelay.Ticks);
        return TimeSpan.FromTicks(Math.Max((long)ticks, interval.Ticks));
    }

    // O tempo esgotado do HttpClient também é OperationCanceledException: só o encerramento passa direto.
    private async Task RunStepAsync(Func<Task<int>> step, string name, CancellationToken stoppingToken)
    {
        try
        {
            await step();
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            LogStepFailed(exception, name);
        }
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];

    [LoggerMessage(Level = LogLevel.Information, Message = "Busca: {Count} registros que já existiam entraram no índice.")]
    private partial void LogBackfilled(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Busca: o passo de {Step} falhou; tenta de novo na próxima volta.")]
    private partial void LogStepFailed(Exception exception, string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "Busca: {Count} vetores calculados com o modelo {Model}.")]
    private partial void LogEmbedded(int count, string model);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Busca: o passo de vetores falhou ({Failures} seguidas); tenta de novo em {Delay}. A busca segue por palavras.")]
    private partial void LogVectorsFailed(Exception exception, int failures, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Information, Message = "Busca: a API de embeddings voltou a responder, depois de {Failures} falhas seguidas.")]
    private partial void LogVectorsRecovered(int failures);
}
