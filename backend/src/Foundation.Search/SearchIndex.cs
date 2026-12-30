using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Foundation.Application;

namespace Foundation.Search;

/// <summary>
/// Mantém o índice em dia com o que muda: o app chama nos handlers dos eventos dele (a nota mudou, a
/// mensagem chegou). Idempotente: refazer o que não mudou não grava nada, e o vetor só é recalculado
/// (depois, em lote, pela manutenção) quando o título ou o texto mudam.
/// </summary>
public sealed class SearchIndex(ISearchDbContext db, SearchSources sources, TimeProvider clock)
{
    /// <summary>
    /// Refaz o trecho de um registro: lê a fonte e grava só se algo mudou. Registro que sumiu ou ficou sem
    /// texto sai do índice.
    /// </summary>
    public async Task RefreshAsync(string kind, Guid sourceId, CancellationToken cancellationToken)
    {
        var source = sources.Get(kind);
        var document = await source.ReadAsync(sourceId, cancellationToken);

        // O evento chega na empresa da origem; o trecho é procurado sem o filtro para achar também o de um registro que sumiu.
        var existing = await db.SearchChunks
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .SingleOrDefaultAsync(chunk => chunk.Kind == kind && chunk.SourceId == sourceId, cancellationToken);

        if (document is null || string.IsNullOrWhiteSpace(document.Body))
        {
            if (existing is not null)
            {
                db.SearchChunks.Remove(existing);
                await db.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        var title = Truncate(document.Title, SearchChunk.MaxTitleLength);
        var body = Truncate(document.Body.Trim(), SearchChunk.MaxBodyLength);
        var hash = Hash(title, body);
        var access = source.Permission ?? SearchChunk.Everyone;
        var links = document.Links.Distinct(StringComparer.Ordinal).ToList();
        if (existing is not null
            && existing.ContentHash == hash
            && existing.Access == access
            && existing.Path == document.Path
            && existing.OccurredAt == document.OccurredAt
            && existing.Links.SequenceEqual(links, StringComparer.Ordinal))
        {
            return;
        }

        var chunk = existing ?? new SearchChunk { TenantId = document.TenantId, Kind = kind, SourceId = sourceId };
        if (chunk.ContentHash != hash)
        {
            chunk.EmbeddingModel = null;
        }

        chunk.Access = access;
        chunk.Title = title;
        chunk.Body = body;
        chunk.Path = document.Path is { } path ? Truncate(path, SearchChunk.MaxPathLength) : null;
        chunk.Links = links;
        chunk.OccurredAt = document.OccurredAt;
        chunk.ContentHash = hash;
        chunk.IndexedAt = clock.GetUtcNow();
        if (existing is null)
        {
            db.SearchChunks.Add(chunk);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Outro processo indexou o mesmo registro ao mesmo tempo: o trecho dele vale.
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Refaz todos os trechos ligados a um registro (<see cref="SearchDocument.Links"/>): ele mudou de nome,
    /// foi juntado em outro ou trocou de dono, e o contexto dos trechos dele mudou junto. Devolve quantos refez.
    /// </summary>
    public async Task<int> RefreshLinkedAsync(string link, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(link);
        var linked = await db.SearchChunks
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(chunk => chunk.Links.Contains(link))
            .Select(chunk => new { chunk.Kind, chunk.SourceId })
            .ToListAsync(cancellationToken);
        foreach (var chunk in linked.Where(chunk => sources.Has(chunk.Kind)))
        {
            await RefreshAsync(chunk.Kind, chunk.SourceId, cancellationToken);
        }

        return linked.Count;
    }

    private static string Hash(string title, string body) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(title + "\n" + body)));

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];
}

/// <summary>As fontes registradas pelo app, pelo tipo.</summary>
public sealed class SearchSources(IEnumerable<ISearchSource> sources)
{
    private readonly Dictionary<string, ISearchSource> _byKind = sources.ToDictionary(source => source.Kind, StringComparer.Ordinal);

    public IReadOnlyCollection<ISearchSource> All => _byKind.Values;

    public bool Has(string kind) => _byKind.ContainsKey(kind);

    public ISearchSource Get(string kind) =>
        _byKind.TryGetValue(kind, out var source)
            ? source
            : throw new InvalidOperationException($"Nenhuma fonte de busca registrada para o tipo '{kind}' (AddSearchSource).");
}
