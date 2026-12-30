using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Foundation.Domain;
using Foundation.Identity;

namespace Foundation.Search;

/// <summary>
/// Um trecho do índice da busca: o texto de um registro de uma fonte do app (<see cref="ISearchSource"/>),
/// com o contexto, para onde leva e o rótulo de acesso (a permissão que a tela exige). É derivado: dá
/// para apagar a tabela inteira e a manutenção reconstrói a partir das fontes.
/// </summary>
/// <remarks>
/// O vetor do significado (<c>embedding</c>) não está no modelo: a coluna só existe quando o Postgres
/// tem a extensão pgvector (<see cref="SearchSchema"/>), e é lida e gravada por SQL.
/// </remarks>
[NotAudited]
public sealed class SearchChunk : Entity, ITenantOwned
{
    public const int MaxKindLength = 40;
    public const int MaxAccessLength = 100;
    public const int MaxTitleLength = 300;
    public const int MaxBodyLength = 20_000;
    public const int MaxPathLength = 500;

    /// <summary>O rótulo de acesso do conteúdo que qualquer pessoa da empresa vê (fonte sem permissão).</summary>
    public const string Everyone = "";

    public Guid TenantId { get; set; }

    /// <summary>O tipo da fonte (<see cref="ISearchSource.Kind"/>).</summary>
    public string Kind { get; set; } = null!;

    public Guid SourceId { get; set; }

    /// <summary>A permissão que a tela exige para ver o conteúdo, ou <see cref="Everyone"/>.</summary>
    public string Access { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string Body { get; set; } = null!;

    public string? Path { get; set; }

    /// <summary>As referências dos registros ligados (<see cref="SearchDocument.Links"/>).</summary>
    public List<string> Links { get; set; } = [];

    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>Hash do título e do texto: o vetor só é recalculado quando eles mudam.</summary>
    public string ContentHash { get; set; } = null!;

    /// <summary>O modelo que gerou o vetor; nulo enquanto o vetor não foi calculado (ou ficou velho).</summary>
    public string? EmbeddingModel { get; set; }

    public DateTimeOffset IndexedAt { get; set; }

    /// <summary>Calculado pelo Postgres (título pesa mais que o texto), em minúsculas e sem acento.</summary>
    public NpgsqlTsVector SearchVector { get; private set; } = null!;
}

public static class SearchModelBuilderExtensions
{
    /// <summary>
    /// O dicionário "simple" (só separa as palavras): não depende dos arquivos de idioma do Postgres, que
    /// nem toda instalação traz. O radical sai da busca por prefixo: "licenças" vira <c>licenc:*</c>.
    /// </summary>
    internal const string TextSearchConfig = "simple";

    /// <summary>
    /// Sem acento dos dois lados ("orcamento" acha "orçamento"), com <c>translate</c>, que vem no Postgres
    /// e serve numa coluna calculada: a extensão unaccent nem sempre está instalada. A busca tira os
    /// mesmos acentos do que foi digitado.
    /// </summary>
    internal const string AccentsFrom = "áàâãäéèêëíìîïóòôõöúùûüçñ";

    internal const string AccentsTo = "aaaaaeeeeiiiiooooouuuucn";

    private static string Folded(string column) => $"translate(lower({column}), '{AccentsFrom}', '{AccentsTo}')";

    /// <summary>
    /// A tabela do índice (<c>search_chunks</c>) no modelo do app, com chave para a empresa
    /// <typeparamref name="TTenant"/>. A migration é gerada no app; o filtro de empresa vem do
    /// <c>PlatformDbContext</c>; a coluna do vetor, a manutenção cria quando o banco tem pgvector.
    /// </summary>
    public static ModelBuilder AddFoundationSearch<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<SearchChunk>(builder =>
        {
            builder.ToTable("search_chunks");
            builder.Property(chunk => chunk.Kind).HasMaxLength(SearchChunk.MaxKindLength);
            builder.Property(chunk => chunk.Access).HasMaxLength(SearchChunk.MaxAccessLength);
            builder.Property(chunk => chunk.Title).HasMaxLength(SearchChunk.MaxTitleLength);
            builder.Property(chunk => chunk.Body).HasMaxLength(SearchChunk.MaxBodyLength);
            builder.Property(chunk => chunk.Path).HasMaxLength(SearchChunk.MaxPathLength);
            builder.PrimitiveCollection(chunk => chunk.Links).HasColumnType("text[]");
            builder.Property(chunk => chunk.ContentHash).HasMaxLength(64);
            builder.Property(chunk => chunk.EmbeddingModel).HasMaxLength(100);
            builder.Property(chunk => chunk.SearchVector)
                .HasComputedColumnSql(
                    $"setweight(to_tsvector('{TextSearchConfig}', {Folded("title")}), 'A') || setweight(to_tsvector('{TextSearchConfig}', {Folded("body")}), 'B')",
                    stored: true);

            // Um registro tem um trecho só: refazer é sobrescrever.
            builder.HasIndex(chunk => new { chunk.Kind, chunk.SourceId }).IsUnique();
            builder.HasIndex(chunk => chunk.SearchVector).HasMethod("GIN");
            builder.HasIndex(chunk => chunk.Links).HasMethod("GIN");
            builder.HasIndex(chunk => new { chunk.TenantId, chunk.OccurredAt });

            builder.HasOne<TTenant>().WithMany().HasForeignKey(chunk => chunk.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        return modelBuilder;
    }
}
