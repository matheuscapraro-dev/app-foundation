using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Labels;

/// <summary>
/// O catálogo de etiquetas da empresa: ler, criar, renomear, recolorir e tirar etiquetas e grupos. Quem
/// pode cada coisa é a rota que diz (<see cref="LabelsOptions"/>); aqui ficam as regras do catálogo.
/// </summary>
public sealed class LabelCatalog(ILabelsDbContext db, IEnumerable<ILabelUsage> usages, IOptions<LabelsOptions> options)
{
    private readonly LabelsOptions _options = options.Value;

    public async Task<LabelCatalogResponse> GetAsync(CancellationToken cancellationToken)
    {
        var groups = await db.LabelGroups
            .AsNoTracking()
            .OrderBy(group => group.Name)
            .ToListAsync(cancellationToken);

        var labels = await db.Labels
            .AsNoTracking()
            .OrderBy(label => label.NormalizedName)
            .Select(label => new { label.Id, label.Name, label.Color, label.GroupId })
            .ToListAsync(cancellationToken);

        var counts = await CountUsesAsync(null, cancellationToken);
        return new LabelCatalogResponse(
            [.. _options.Scopes],
            [.. groups.Select(ToResponse)],
            [.. labels.Select(label => new LabelResponse(label.Id, label.Name, label.Color, label.GroupId, counts.GetValueOrDefault(label.Id)))],
            _options.MaxPerItem);
    }

    /// <summary>Cria uma etiqueta solta (sem <paramref name="groupId"/>) ou num grupo.</summary>
    public async Task<Result<LabelResponse>> CreateLabelAsync(LabelInput input, Guid? groupId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var invalid = Validate(input);
        if (invalid is not null)
        {
            return invalid;
        }

        if (groupId is { } id && !await db.LabelGroups.AnyAsync(group => group.Id == id, cancellationToken))
        {
            return LabelErrors.GroupNotFound;
        }

        if (await NameTakenAsync(input.Name, groupId, exceptLabelId: null, cancellationToken))
        {
            return LabelErrors.NameTaken;
        }

        var label = Label.Create(input.Name, input.Color, groupId);
        db.Labels.Add(label);
        await db.SaveChangesAsync(cancellationToken);
        return new LabelResponse(label.Id, label.Name, label.Color, label.GroupId, 0);
    }

    /// <summary>Renomeia ou recolore a etiqueta; vale em todos os registros que a têm.</summary>
    public async Task<Result<LabelResponse>> UpdateLabelAsync(Guid labelId, LabelInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var invalid = Validate(input);
        if (invalid is not null)
        {
            return invalid;
        }

        var label = await db.Labels.FirstOrDefaultAsync(candidate => candidate.Id == labelId, cancellationToken);
        if (label is null)
        {
            return LabelErrors.NotFound;
        }

        if (await NameTakenAsync(input.Name, label.GroupId, label.Id, cancellationToken))
        {
            return LabelErrors.NameTaken;
        }

        label.Update(input.Name, input.Color);
        await db.SaveChangesAsync(cancellationToken);
        var counts = await CountUsesAsync(label.Id, cancellationToken);
        return new LabelResponse(label.Id, label.Name, label.Color, label.GroupId, counts.GetValueOrDefault(label.Id));
    }

    /// <summary>Tira a etiqueta da empresa: ela sai de todos os registros (pelo banco, em cascata).</summary>
    public async Task<Result> RemoveLabelAsync(Guid labelId, CancellationToken cancellationToken)
    {
        var label = await db.Labels.FirstOrDefaultAsync(candidate => candidate.Id == labelId, cancellationToken);
        if (label is null)
        {
            return LabelErrors.NotFound;
        }

        label.MarkRemoved();
        db.Labels.Remove(label);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<LabelGroupResponse>> CreateGroupAsync(LabelGroupInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var invalid = Validate(input);
        if (invalid is not null)
        {
            return invalid;
        }

        var group = LabelGroup.Create(input.Name, input.Selection, input.Scopes, input.Required);
        db.LabelGroups.Add(group);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(group);
    }

    public async Task<Result<LabelGroupResponse>> UpdateGroupAsync(Guid groupId, LabelGroupInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var invalid = Validate(input);
        if (invalid is not null)
        {
            return invalid;
        }

        var group = await db.LabelGroups.FirstOrDefaultAsync(candidate => candidate.Id == groupId, cancellationToken);
        if (group is null)
        {
            return LabelErrors.GroupNotFound;
        }

        group.Update(input.Name, input.Selection, input.Scopes, input.Required);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(group);
    }

    /// <summary>Tira o grupo e as etiquetas dele (que saem dos registros).</summary>
    public async Task<Result> RemoveGroupAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var group = await db.LabelGroups.FirstOrDefaultAsync(candidate => candidate.Id == groupId, cancellationToken);
        if (group is null)
        {
            return LabelErrors.GroupNotFound;
        }

        group.MarkRemoved();
        db.LabelGroups.Remove(group);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static LabelGroupResponse ToResponse(LabelGroup group) =>
        new(group.Id, group.Name, group.Selection, group.Scopes, group.Required);

    private static Error? Validate(LabelInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > Label.MaxNameLength)
        {
            return LabelErrors.Field("name", $"Dê um nome de até {Label.MaxNameLength} caracteres.");
        }

        return Enum.IsDefined(input.Color) ? null : LabelErrors.Field("color", "Escolha uma das cores da paleta.");
    }

    private Error? Validate(LabelGroupInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > LabelGroup.MaxNameLength)
        {
            return LabelErrors.Field("name", $"Dê um nome de até {LabelGroup.MaxNameLength} caracteres.");
        }

        if (!Enum.IsDefined(input.Selection))
        {
            return LabelErrors.Field("selection", "Escolha se vale uma etiqueta só ou várias.");
        }

        if (input.Scopes is not { Count: > 0 })
        {
            return LabelErrors.Field("scopes", "Escolha onde o grupo vale.");
        }

        return input.Scopes.All(_options.HasScope) ? null : LabelErrors.Field("scopes", "Algum dos lugares escolhidos não existe neste app.");
    }

    private Task<bool> NameTakenAsync(string name, Guid? groupId, Guid? exceptLabelId, CancellationToken cancellationToken)
    {
        var normalized = Label.Normalize(name);
        return db.Labels.AnyAsync(
            label => label.GroupId == groupId && label.NormalizedName == normalized && label.Id != exceptLabelId,
            cancellationToken);
    }

    /// <summary>Em quantos registros cada etiqueta está (só <paramref name="labelId"/>, quando dado).</summary>
    private async Task<Dictionary<Guid, int>> CountUsesAsync(Guid? labelId, CancellationToken cancellationToken)
    {
        var counts = new Dictionary<Guid, int>();
        var sources = usages.Select(usage => usage.UsedLabelIds()).Prepend(db.LabelAssignments.Select(assignment => assignment.LabelId));

        // Uma consulta por fonte, uma depois da outra: o DbContext não aceita consultas em paralelo.
        foreach (var source in sources)
        {
            var query = labelId is { } id ? source.Where(candidate => candidate == id) : source;
            var rows = await query
                .GroupBy(candidate => candidate)
                .Select(group => new { Id = group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                counts[row.Id] = counts.GetValueOrDefault(row.Id) + row.Count;
            }
        }

        return counts;
    }
}
