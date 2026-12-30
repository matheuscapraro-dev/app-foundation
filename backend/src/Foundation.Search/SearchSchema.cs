using Microsoft.EntityFrameworkCore;

namespace Foundation.Search;

/// <summary>
/// A parte vetorial do índice, que depende da extensão pgvector. Sem ela (o Postgres de quem desenvolve,
/// ou o servidor antes da imagem com a extensão), a busca é só por palavras e tudo o mais funciona. Com
/// ela, a coluna do vetor e o índice HNSW são criados aqui (pela manutenção, ao subir), sem migration nova
/// quando a extensão chega.
/// </summary>
public sealed class SearchSchema(ISearchDbContext db)
{
    private static readonly TimeSpan RecheckEvery = TimeSpan.FromMinutes(5);
    private static readonly Lock Gate = new();
    private static (bool Available, long CheckedAt)? _cached;

    /// <summary>Liga a extensão (se o usuário do banco puder; senão quem cuida do servidor liga) e cria a coluna e o índice.</summary>
    public async Task EnsureAsync(CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(
            $"""
            DO $$
            BEGIN
              IF EXISTS (SELECT 1 FROM pg_available_extensions WHERE name = 'vector') THEN
                BEGIN
                  CREATE EXTENSION IF NOT EXISTS vector;
                EXCEPTION WHEN insufficient_privilege THEN
                  NULL;
                END;
              END IF;
              IF EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'vector') THEN
                ALTER TABLE search_chunks ADD COLUMN IF NOT EXISTS embedding vector({EmbeddingOptions.Dimensions});
                CREATE INDEX IF NOT EXISTS ix_search_chunks_embedding ON search_chunks USING hnsw (embedding vector_cosine_ops);
              END IF;
            END
            $$;
            """,
            cancellationToken);
        Forget();
    }

    /// <summary>A coluna do vetor existe? Guardado por alguns minutos; quando aparece, fica.</summary>
    public async Task<bool> IsVectorAvailableAsync(CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            if (_cached is { } cached && (cached.Available || TimeSpan.FromMilliseconds(Environment.TickCount64 - cached.CheckedAt) < RecheckEvery))
            {
                return cached.Available;
            }
        }

        var available = await db.Database
            .SqlQueryRaw<bool>("SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'search_chunks' AND column_name = 'embedding') AS \"Value\"")
            .SingleAsync(cancellationToken);
        lock (Gate)
        {
            _cached = (available, Environment.TickCount64);
        }

        return available;
    }

    private static void Forget()
    {
        lock (Gate)
        {
            _cached = null;
        }
    }
}
