using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Search;

/// <summary>
/// A busca híbrida: por palavras (tsvector, sem acento e pelo radical) e, quando há vetor, por
/// significado (pgvector, HNSW), combinadas pela posição de cada trecho em cada lista (Reciprocal Rank
/// Fusion). A empresa e o rótulo de acesso filtram antes de ordenar: um trecho de outra empresa, ou de
/// um tipo que a pessoa não pode ver, nunca entra na disputa. Depois, cada fonte ainda esconde o que a
/// regra dela esconde (<see cref="ISearchSource.HiddenAsync"/>).
/// </summary>
public sealed partial class ContentSearch(
    ISearchDbContext db,
    ITenantContext tenantContext,
    SearchSources sources,
    SearchSchema schema,
    ITextEmbedder embedder,
    IMemoryCache cache,
    ILogger<ContentSearch> logger)
{
    /// <summary>Quantos candidatos cada lista leva para a fusão.</summary>
    private const int Candidates = 40;

    /// <summary>A constante do RRF: amortece a diferença entre o primeiro e o décimo de cada lista.</summary>
    private const double RankConstant = 60;

    /// <summary>Quanto a busca espera o vetor da pergunta antes de seguir só com as palavras.</summary>
    private static readonly TimeSpan EmbeddingDeadline = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Busca na empresa do escopo, só nos tipos cuja permissão <paramref name="canSee"/> libera. Ninguém
    /// liberado: proibido (<c>search.forbidden</c>); texto vazio ou limite fora: inválido.
    /// </summary>
    public async Task<Result<IReadOnlyList<SearchHit>>> SearchAsync(SearchQuery query, Func<string, bool> canSee, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(canSee);
        var text = query.Text?.Trim() ?? string.Empty;
        if (Invalid(text, query) is { } invalid)
        {
            return invalid;
        }

        var visible = sources.All
            .Where(source => query.Kinds is not { Count: > 0 } kinds || kinds.Contains(source.Kind))
            .Where(source => source.Permission is not { } permission || canSee(permission))
            .ToList();
        if (visible.Count == 0)
        {
            return Error.Forbidden("search.forbidden", "Você não tem permissão para buscar nesse conteúdo.");
        }

        var tenantId = tenantContext.TenantId
            ?? throw new InvalidOperationException("A busca precisa de uma empresa no escopo.");
        var kinds = visible.Select(source => source.Kind).ToArray();
        var labels = visible.Select(source => source.Permission ?? SearchChunk.Everyone).Distinct(StringComparer.Ordinal).ToArray();
        var terms = SearchTerms.Of(text);

        var lexical = terms.Count == 0 ? [] : await LexicalAsync(terms, kinds, labels, cancellationToken);
        var semantic = await SemanticAsync(tenantId, text, kinds, labels, cancellationToken);

        var scores = new Dictionary<Guid, double>();
        foreach (var ranking in new[] { lexical, semantic })
        {
            for (var position = 0; position < ranking.Count; position++)
            {
                scores[ranking[position]] = scores.GetValueOrDefault(ranking[position]) + (1 / (RankConstant + position + 1));
            }
        }

        // Leva o dobro: a regra de cada fonte ainda pode esconder alguns.
        var best = scores.OrderByDescending(entry => entry.Value).Take(query.Limit * 2).ToDictionary(entry => entry.Key, entry => entry.Value);
        if (best.Count == 0)
        {
            return Result<IReadOnlyList<SearchHit>>.Success([]);
        }

        var ids = best.Keys.ToArray();
        var chunks = await db.SearchChunks.AsNoTracking()
            .Where(chunk => ids.Contains(chunk.Id) && kinds.Contains(chunk.Kind) && labels.Contains(chunk.Access))
            .ToListAsync(cancellationToken);
        var hits = chunks
            .OrderByDescending(chunk => best[chunk.Id])
            .Select(chunk => new SearchHit(
                chunk.Kind,
                chunk.SourceId,
                chunk.Title,
                SearchTerms.Snippet(chunk.Body, terms),
                chunk.OccurredAt,
                chunk.Path,
                chunk.Links,
                Math.Round(best[chunk.Id], 5)))
            .ToList();

        var hidden = new HashSet<(string, Guid)>();
        foreach (var group in hits.GroupBy(hit => hit.Kind))
        {
            foreach (var sourceId in await sources.Get(group.Key).HiddenAsync([.. group], cancellationToken))
            {
                hidden.Add((group.Key, sourceId));
            }
        }

        return Result<IReadOnlyList<SearchHit>>.Success(
            [.. hits.Where(hit => !hidden.Contains((hit.Kind, hit.SourceId))).Take(query.Limit)]);
    }

    private static Error? Invalid(string text, SearchQuery query)
    {
        var details = new Dictionary<string, string[]>();
        if (text.Length == 0)
        {
            details["text"] = ["Diga o que procurar."];
        }
        else if (text.Length > SearchOptions.MaxQueryLength)
        {
            details["text"] = [$"A busca tem no máximo {SearchOptions.MaxQueryLength} caracteres."];
        }

        if (query.Limit is < 1 or > SearchOptions.MaxLimit)
        {
            details["limit"] = [$"O limite vai de 1 a {SearchOptions.MaxLimit}."];
        }

        return details.Count == 0 ? null : Error.Validation(details);
    }

    /// <summary>Qualquer termo casa (OU), e quem casa mais termos, e no título, sobe: pergunta em linguagem natural não exige todas as palavras.</summary>
    private Task<List<Guid>> LexicalAsync(IReadOnlyList<string> terms, string[] kinds, string[] labels, CancellationToken cancellationToken)
    {
        var expression = SearchTerms.Expression(terms);
        return db.SearchChunks.AsNoTracking()
            .Where(chunk => kinds.Contains(chunk.Kind) && labels.Contains(chunk.Access)
                && chunk.SearchVector.Matches(EF.Functions.ToTsQuery(SearchModelBuilderExtensions.TextSearchConfig, expression)))
            .OrderByDescending(chunk => chunk.SearchVector.RankCoverDensity(EF.Functions.ToTsQuery(SearchModelBuilderExtensions.TextSearchConfig, expression)))
            .ThenByDescending(chunk => chunk.OccurredAt)
            .Select(chunk => chunk.Id)
            .Take(Candidates)
            .ToListAsync(cancellationToken);
    }

    private async Task<List<Guid>> SemanticAsync(Guid tenantId, string query, string[] kinds, string[] labels, CancellationToken cancellationToken)
    {
        if (!embedder.IsAvailable || !await schema.IsVectorAvailableAsync(cancellationToken))
        {
            return [];
        }

        float[] vector;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(EmbeddingDeadline);
            vector = (await cache.GetOrCreateAsync(
                $"foundation:search:query:{embedder.Model}:{query}",
                async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                    entry.Size = 1;
                    return (await embedder.EmbedAsync([query], deadline.Token))[0];
                }))!;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // O modelo fora do ar, lento ou com o circuito aberto não derruba a busca: fica a busca por palavras.
            LogEmbeddingFailed(exception);
            return [];
        }

        var text = VectorText.Format(vector);
        var model = embedder.Model;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Com o filtro de empresa, o HNSW continua procurando até achar candidatos dela (pgvector 0.8).
        await db.Database.ExecuteSqlRawAsync("SET LOCAL hnsw.iterative_scan = relaxed_order", cancellationToken);
        var ids = await db.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value" FROM search_chunks
                WHERE tenant_id = {tenantId} AND kind = ANY({kinds}) AND access = ANY({labels}) AND embedding_model = {model}
                ORDER BY embedding <=> {text}::vector
                LIMIT {Candidates}
                """)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ids;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A busca por significado ficou de fora: o modelo de embeddings não respondeu.")]
    private partial void LogEmbeddingFailed(Exception exception);
}
