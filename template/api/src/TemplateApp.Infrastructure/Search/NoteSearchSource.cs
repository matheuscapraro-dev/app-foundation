using Microsoft.EntityFrameworkCore;
using TemplateApp.Domain.Identity;
using TemplateApp.Infrastructure.Persistence;
using Foundation.Application;
using Foundation.Notes;
using Foundation.Search;

namespace TemplateApp.Infrastructure.Search;

/// <summary>
/// As notas da equipe na busca: o título e o caminho vêm do registro da nota (<see cref="INoteTargets"/>),
/// e a nota de um registro que a pessoa não vê fica de fora. Tipo de conteúdo novo do app (o texto de uma
/// tarefa, um comentário) é outra fonte como esta, registrada com <c>AddSearchSource</c> (receita em
/// docs/arquitetura.md, "Busca").
/// </summary>
internal sealed class NoteSearchSource(AppDbContext db, INoteTargets targets) : ISearchSource
{
    public const string NoteKind = "note";

    public string Kind => NoteKind;

    public string? Permission => Permissions.AppUse;

    public async Task<SearchDocument?> ReadAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        // A outbox já pôs a empresa da nota no escopo; sem filtro, a manutenção (sem empresa) também lê.
        var note = await db.Notes.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking()
            .Where(candidate => candidate.Id == sourceId)
            .Select(candidate => new { candidate.TenantId, candidate.Target, candidate.Body, candidate.CreatedAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (note is null)
        {
            return null;
        }

        // O registro que sumiu não é descrito: a nota dele sai da busca.
        var described = await targets.DescribeAsync([note.Target], cancellationToken);
        if (!described.TryGetValue(note.Target, out var info))
        {
            return null;
        }

        var separator = info.Path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        return new SearchDocument(
            note.TenantId,
            $"Nota sobre {info.Title}",
            note.Body,
            note.CreatedAt,
            $"{info.Path}{separator}note={sourceId}",
            [note.Target]);
    }

    public IQueryable<Guid> SourceIds() => db.Notes.IgnoreQueryFilters([QueryFilters.Tenant]).Select(note => note.Id);

    /// <summary>As notas dos registros que quem busca não vê (a mesma regra da tela de notas).</summary>
    public async Task<IReadOnlySet<Guid>> HiddenAsync(IReadOnlyCollection<SearchHit> hits, CancellationToken cancellationToken)
    {
        var hidden = new HashSet<Guid>();
        foreach (var group in hits.GroupBy(hit => hit.Links.Count > 0 ? hit.Links[0] : string.Empty))
        {
            if (group.Key.Length == 0 || await targets.AccessAsync(group.Key, cancellationToken) == NoteAccess.None)
            {
                hidden.UnionWith(group.Select(hit => hit.SourceId));
            }
        }

        return hidden;
    }
}

/// <summary>A nota que nasce, muda ou é apagada refaz o trecho dela no índice da busca.</summary>
internal sealed class NoteSearchIndexing(SearchIndex index) : IDomainEventHandler<NoteChanged>, IDomainEventHandler<NoteDeleted>
{
    public Task Handle(NoteChanged domainEvent, CancellationToken cancellationToken) =>
        index.RefreshAsync(NoteSearchSource.NoteKind, domainEvent.NoteId, cancellationToken);

    public Task Handle(NoteDeleted domainEvent, CancellationToken cancellationToken) =>
        index.RefreshAsync(NoteSearchSource.NoteKind, domainEvent.NoteId, cancellationToken);
}
