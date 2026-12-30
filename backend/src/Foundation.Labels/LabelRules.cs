using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Labels;

/// <summary>
/// As regras dos grupos sobre as etiquetas de um registro: se existem, se valem no escopo, quantas, uma
/// só por grupo e o que é obrigatório. Serve também a quem guarda as marcações em tabela própria.
/// </summary>
public sealed class LabelRules(ILabelsDbContext db, IOptions<LabelsOptions> options)
{
    /// <summary>Confere as etiquetas que se quer pôr num registro do escopo.</summary>
    public async Task<Result> CheckChoiceAsync(string scope, IReadOnlyCollection<Guid> labelIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(labelIds);
        var max = options.Value.MaxPerItem;
        if (labelIds.Count > max)
        {
            return LabelErrors.TooMany(max);
        }

        var labels = await db.Labels
            .AsNoTracking()
            .Where(label => labelIds.Contains(label.Id))
            .Select(label => new { label.Id, label.GroupId })
            .ToListAsync(cancellationToken);
        if (labels.Count != labelIds.Distinct().Count())
        {
            return LabelErrors.UnknownLabel;
        }

        var groupIds = labels.Where(label => label.GroupId is not null).Select(label => label.GroupId!.Value).ToHashSet();
        if (groupIds.Count == 0)
        {
            return Result.Success();
        }

        var groups = await db.LabelGroups
            .AsNoTracking()
            .Where(group => groupIds.Contains(group.Id))
            .ToListAsync(cancellationToken);
        foreach (var group in groups)
        {
            if (!group.AppliesTo(scope))
            {
                return LabelErrors.OutOfScope(group.Name);
            }

            if (group.Selection == LabelSelection.One && labels.Count(label => label.GroupId == group.Id) > 1)
            {
                return LabelErrors.SingleChoice(group.Name);
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// O registro tem uma etiqueta de cada grupo obrigatório do escopo? O app chama nos momentos em que
    /// cobra (ao avançar, ao fechar); o erro diz o primeiro grupo que falta.
    /// </summary>
    public async Task<Result> CheckRequiredAsync(string scope, IReadOnlyCollection<Guid> labelIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(labelIds);
        var required = (await db.LabelGroups
                .AsNoTracking()
                .Where(group => group.Required)
                .OrderBy(group => group.Name)
                .ToListAsync(cancellationToken))
            .Where(group => group.AppliesTo(scope))
            .ToList();
        if (required.Count == 0)
        {
            return Result.Success();
        }

        var covered = await db.Labels
            .AsNoTracking()
            .Where(label => labelIds.Contains(label.Id) && label.GroupId != null)
            .Select(label => label.GroupId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        var missing = required.Find(group => !covered.Contains(group.Id));
        return missing is null ? Result.Success() : LabelErrors.Required(missing.Name);
    }
}

/// <summary>
/// As etiquetas dos registros do app guardadas pela plataforma (<see cref="LabelAssignment"/>): ler,
/// trocar e filtrar. Não grava: entra na gravação do caso de uso do app, junto com o resto.
/// </summary>
public sealed class ItemLabels(ILabelsDbContext db, LabelRules rules, TimeProvider timeProvider)
{
    /// <summary>As etiquetas de cada registro (só os que têm alguma aparecem), na ordem do nome.</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> OfAsync(string scope, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var rows = await db.LabelAssignments
            .AsNoTracking()
            .Where(assignment => assignment.Scope == scope && itemIds.Contains(assignment.ItemId))
            .Join(db.Labels, assignment => assignment.LabelId, label => label.Id, (assignment, label) => new { assignment.ItemId, label.Id, label.NormalizedName })
            .OrderBy(row => row.NormalizedName)
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.ItemId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<Guid>)[.. group.Select(row => row.Id)]);
    }

    /// <summary>
    /// Troca as etiquetas do registro pela lista dada, conferindo a escolha (<see cref="LabelRules"/>).
    /// Devolve os nomes que entraram e saíram; quem chama grava.
    /// </summary>
    public async Task<Result<LabelChange>> SetAsync(string scope, Guid itemId, IReadOnlyCollection<Guid> labelIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(labelIds);
        var wanted = labelIds.Distinct().ToList();
        var valid = await rules.CheckChoiceAsync(scope, wanted, cancellationToken);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var current = await db.LabelAssignments
            .Where(assignment => assignment.Scope == scope && assignment.ItemId == itemId)
            .ToListAsync(cancellationToken);
        var removed = current.Where(assignment => !wanted.Contains(assignment.LabelId)).ToList();
        var added = wanted.Where(id => current.TrueForAll(assignment => assignment.LabelId != id)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return new LabelChange([], []);
        }

        db.LabelAssignments.RemoveRange(removed);
        var now = timeProvider.GetUtcNow();
        db.LabelAssignments.AddRange(added.Select(id => new LabelAssignment(scope, itemId, id, now)));

        var touched = removed.Select(assignment => assignment.LabelId).Concat(added).ToList();
        var names = await db.Labels
            .AsNoTracking()
            .Where(label => touched.Contains(label.Id))
            .ToDictionaryAsync(label => label.Id, label => label.Name, cancellationToken);
        return new LabelChange(
            [.. added.Select(id => names[id]).Order(StringComparer.CurrentCulture)],
            [.. removed.Select(assignment => names.GetValueOrDefault(assignment.LabelId, "")).Where(name => name.Length > 0).Order(StringComparer.CurrentCulture)]);
    }

    /// <summary>Tira todas as etiquetas do registro (quando ele sai do app); quem chama grava.</summary>
    public async Task ClearAsync(string scope, Guid itemId, CancellationToken cancellationToken) =>
        db.LabelAssignments.RemoveRange(await db.LabelAssignments
            .Where(assignment => assignment.Scope == scope && assignment.ItemId == itemId)
            .ToListAsync(cancellationToken));

    /// <summary>
    /// Os registros do escopo com a etiqueta, para filtrar uma lista do app:
    /// <c>tasks.Where(task =&gt; itemLabels.Tagged("task", id).Contains(task.Id))</c>.
    /// </summary>
    public IQueryable<Guid> Tagged(string scope, Guid labelId) =>
        db.LabelAssignments
            .Where(assignment => assignment.Scope == scope && assignment.LabelId == labelId)
            .Select(assignment => assignment.ItemId);
}
