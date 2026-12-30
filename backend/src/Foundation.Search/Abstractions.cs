using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Foundation.Search;

/// <summary>
/// O que a busca lê e grava no banco do app. O contexto do app implementa (a tabela entra no modelo com
/// <see cref="SearchModelBuilderExtensions.AddFoundationSearch"/>); <see cref="Database"/> e
/// <see cref="ChangeTracker"/> já vêm do <see cref="DbContext"/>.
/// </summary>
public interface ISearchDbContext
{
    DbSet<SearchChunk> SearchChunks { get; }

    DatabaseFacade Database { get; }

    ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Um tipo de conteúdo do app que entra na busca (as notas, as mensagens, os comentários). O app registra
/// uma fonte por tipo (<see cref="SearchDependencyInjection.AddSearchSource{TSource}"/>) e chama
/// <see cref="SearchIndex.RefreshAsync"/> quando um registro dela muda; o resto (o que já existia, o que
/// sumiu sem evento, os vetores) a manutenção faz.
/// </summary>
public interface ISearchSource
{
    /// <summary>O tipo, curto e em minúsculas (<c>note</c>, <c>message</c>). Gravado em cada trecho: não renomear.</summary>
    string Kind { get; }

    /// <summary>A permissão que a tela exige para ver este conteúdo. Nula: quem está logado na empresa.</summary>
    string? Permission { get; }

    /// <summary>
    /// O registro como entra no índice, ou nulo se ele sumiu ou não tem texto (aí ele sai do índice).
    /// Lido sem o filtro de empresa: a manutenção indexa todas, e o documento diz de qual empresa é.
    /// </summary>
    Task<SearchDocument?> ReadAsync(Guid sourceId, CancellationToken cancellationToken);

    /// <summary>
    /// Os ids de todos os registros desta fonte que têm texto, de todas as empresas, numa consulta no
    /// mesmo contexto do índice: a manutenção indexa os que faltam e tira os trechos dos que sumiram.
    /// </summary>
    IQueryable<Guid> SourceIds();

    /// <summary>
    /// Dos trechos achados desta fonte, os que quem busca não pode ver por uma regra além da permissão
    /// (a conversa privada de outra pessoa). Chamado depois de ordenar, com poucos trechos.
    /// </summary>
    Task<IReadOnlySet<Guid>> HiddenAsync(IReadOnlyCollection<SearchHit> hits, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
}

/// <summary>Um registro como entra no índice.</summary>
/// <param name="TenantId">A empresa do registro.</param>
/// <param name="Title">O contexto, que pesa mais na busca e abre o resultado: "Nota da venda Renovação Acme", "Mensagem de Maria".</param>
/// <param name="Body">O texto em si.</param>
/// <param name="OccurredAt">Quando foi escrito: desempata e ordena o que casa igual.</param>
/// <param name="Path">Onde o resultado abre no front do app (<c>/deals/123?note=456</c>); nulo se não abre em lugar nenhum.</param>
/// <param name="Links">
/// As referências <c>&lt;app&gt;/&lt;tipo&gt;/&lt;id&gt;</c> dos registros ligados (a venda, a conta, a pessoa),
/// para quem recebe o resultado pedir o detalhe, e para refazer os trechos quando um deles muda
/// (<see cref="SearchIndex.RefreshLinkedAsync"/>).
/// </param>
public sealed record SearchDocument(
    Guid TenantId,
    string Title,
    string? Body,
    DateTimeOffset OccurredAt,
    string? Path,
    IReadOnlyList<string> Links);

/// <summary>
/// Um trecho achado: de onde vem, para onde leva e um pedaço do texto em volta do que casou. Sem o texto
/// inteiro de propósito: quem chamou (às vezes um agente) paga cada palavra e pede o resto se precisar.
/// </summary>
/// <param name="Score">Quão bem casa com a busca, para ordenar; não é comparável entre buscas.</param>
public sealed record SearchHit(
    string Kind,
    Guid SourceId,
    string Title,
    string Snippet,
    DateTimeOffset OccurredAt,
    string? Path,
    IReadOnlyList<string> Links,
    double Score);

/// <summary>O que procurar.</summary>
/// <param name="Text">Em linguagem natural: "o cliente reclamou do prazo de entrega".</param>
/// <param name="Limit">Quantos trechos no máximo (até <see cref="SearchOptions.MaxLimit"/>).</param>
/// <param name="Kinds">Só nestes tipos de conteúdo; nulo ou vazio: em todos os que a pessoa vê.</param>
public sealed record SearchQuery(string Text, int Limit = SearchOptions.DefaultLimit, IReadOnlyCollection<string>? Kinds = null);

public sealed class SearchOptions
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 25;
    public const int MaxQueryLength = 300;
}
