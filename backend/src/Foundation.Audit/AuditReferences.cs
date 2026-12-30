using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Audit;

/// <summary>
/// O que a trilha sabe dos outros registros, na leitura. Um campo que guarda um id (a empresa da venda, o
/// arquivo do anexo, o responsável) sai com o nome que a pessoa reconhece ao lado: o do registro apontado pela
/// chave estrangeira do modelo, como está hoje; o que a própria trilha guardou, se ele já saiu de vez; ou o
/// da pessoa, pelo <see cref="IAuditPersonNames"/> do app. E a trilha de um registro ganha a criação e a
/// exclusão dos que nascem dentro dele (<c>ListedIn</c>). Nada disto é gravado: a gravação continua barata, e as
/// linhas antigas ganham os nomes também.
/// </summary>
public sealed class AuditReferences(
    IAuditDbContext db,
    AuditModel model,
    ITenantContext tenantContext,
    IEnumerable<IAuditPersonNames> people)
{
    private static readonly MethodInfo LabelsMethod = Method(nameof(LabelsOfAsync));
    private static readonly MethodInfo IdsMethod = Method(nameof(IdsOf));
    private static readonly MethodInfo FactsMethod = Method(nameof(FactsOfAsync));

    private readonly DbContext? _context = db as DbContext;

    /// <summary>
    /// A criação, a exclusão e a restauração dos registros que nascem dentro de <paramref name="type"/>
    /// <paramref name="id"/> (as vendas de uma conta), como condição para somar à trilha dele. Nulo quando
    /// nenhum tipo se lista nele.
    /// </summary>
    internal Expression<Func<AuditEntry, bool>>? ListedIn(string type, string id)
    {
        if (_context is null || tenantContext.TenantId is not { } tenantId || !Guid.TryParse(id, out var parentId)
            || model.EntityOf(_context.Model, type) is not { } parent)
        {
            return null;
        }

        Expression<Func<AuditEntry, bool>>? listed = null;
        foreach (var (childType, keyName) in model.ListedIn(parent))
        {
            if (_context.Model.FindEntityType(childType) is not { } child
                || AuditModel.KeyOf(child) is not { } key
                || child.FindProperty(keyName) is not { } parentKey
                || Nullable.GetUnderlyingType(parentKey.ClrType) is var underlying && (underlying ?? parentKey.ClrType) != typeof(Guid))
            {
                continue;
            }

            var name = model.NameOf(childType);
            var ids = (IQueryable<string>)IdsMethod.MakeGenericMethod(childType).Invoke(
                null, [_context, key.Name, parentKey.Name, parentKey.IsNullable, parentId, TenantOf(child, tenantId)])!;
            Expression<Func<AuditEntry, bool>> one = entry =>
                entry.EntityType == name
                && (entry.Operation == AuditOperation.Created || entry.Operation == AuditOperation.Deleted || entry.Operation == AuditOperation.Restored)
                && ids.Contains(entry.EntityId);
            listed = listed is null ? one : Or(listed, one);
        }

        return listed;
    }

    /// <summary>As linhas com o nome ao lado de cada id que aponta para um registro ou para uma pessoa.</summary>
    internal async Task<IReadOnlyList<AuditEntryResponse>> NameAsync(IReadOnlyList<AuditEntryResponse> entries, CancellationToken cancellationToken)
    {
        if (_context is null || tenantContext.TenantId is not { } tenantId || entries.Count == 0)
        {
            return entries;
        }

        // O que cada campo aponta: um registro do modelo (pela chave estrangeira) ou, talvez, uma pessoa.
        var wanted = new Dictionary<IEntityType, HashSet<Guid>>();
        var maybePeople = new HashSet<Guid>();
        var targets = new Dictionary<(string Type, string Field), IEntityType?>();
        foreach (var entry in entries)
        {
            var entity = model.EntityOf(_context.Model, entry.EntityType);
            foreach (var change in entry.Changes.Where(change => !change.Masked))
            {
                if (!targets.TryGetValue((entry.EntityType, change.Field), out var target))
                {
                    target = entity?.FindProperty(change.Field) is { } property ? model.ReferenceOf(property) : null;
                    targets[(entry.EntityType, change.Field)] = target;
                }

                foreach (var id in new[] { IdOf(change.Before), IdOf(change.After) }.OfType<Guid>())
                {
                    if (target is not null)
                    {
                        (wanted.TryGetValue(target, out var ids) ? ids : wanted[target] = []).Add(id);
                    }
                    else if (LooksLikePerson(change.Field))
                    {
                        maybePeople.Add(id);
                    }
                }
            }
        }

        if (wanted.Count == 0 && maybePeople.Count == 0)
        {
            return entries;
        }

        var names = new Dictionary<(IEntityType?, Guid), string>();
        foreach (var (target, ids) in wanted)
        {
            foreach (var (id, name) in await LabelsAsync(target, [.. ids], tenantId, cancellationToken))
            {
                names[(target, id)] = name;
            }
        }

        var facts = await FactsAsync(entries, targets, tenantId, cancellationToken);
        var personNames = people.LastOrDefault();
        foreach (var id in maybePeople)
        {
            if (personNames?.NameOf(id) is { Length: > 0 } name)
            {
                names[(null, id)] = name;
            }
        }

        string? NameOf(string type, AuditChangeResponse change, JsonElement? value) =>
            IdOf(value) is { } id && names.TryGetValue((targets.GetValueOrDefault((type, change.Field)), id), out var name) ? name : null;

        return [.. entries.Select(entry =>
        {
            var changes = entry.Changes
                .Select(change => change.Masked ? change : change with
                {
                    BeforeLabel = NameOf(entry.EntityType, change, change.Before),
                    AfterLabel = NameOf(entry.EntityType, change, change.After),
                })
                .ToList();
            return entry with
            {
                Changes = changes,
                EntityLabel = entry.EntityLabel ?? BorrowedLabel(entry.EntityType, changes),
                EntityFacts = LabelReferenceOf(entry) is { } reference ? facts.GetValueOrDefault(reference) : null,
            };
        })];
    }

    /// <summary>O id do registro que dá nome ao da linha (<c>LabelFrom</c>), quando a linha o diz.</summary>
    private Guid? LabelReferenceOf(AuditEntryResponse entry) =>
        model.EntityOf(_context!.Model, entry.EntityType) is { } entity && model.LabelReferenceOf(entity) is { } field
        && entry.Changes.FirstOrDefault(change => change.Field == field && !change.Masked) is { } reference
            ? IdOf(reference.After) ?? IdOf(reference.Before)
            : null;

    /// <summary>O que os registros que dão nome a outros têm a dizer (<c>Facts</c>), numa consulta por tipo.</summary>
    private async Task<Dictionary<Guid, IReadOnlyList<AuditFactResponse>>> FactsAsync(
        IReadOnlyList<AuditEntryResponse> entries,
        Dictionary<(string Type, string Field), IEntityType?> targets,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var wanted = new Dictionary<IEntityType, HashSet<Guid>>();
        foreach (var entry in entries)
        {
            if (LabelReferenceOf(entry) is { } id
                && model.LabelReferenceOf(model.EntityOf(_context!.Model, entry.EntityType)!) is { } field
                && targets.GetValueOrDefault((entry.EntityType, field)) is { } target
                && model.FactsOf(target).Count > 0)
            {
                (wanted.TryGetValue(target, out var ids) ? ids : wanted[target] = []).Add(id);
            }
        }

        var facts = new Dictionary<Guid, IReadOnlyList<AuditFactResponse>>();
        foreach (var (target, ids) in wanted)
        {
            var fields = model.FactsOf(target);
            var type = model.NameOf(target.ClrType);
            var rows = await (Task<Dictionary<Guid, object?[]>>)FactsMethod.MakeGenericMethod(target.ClrType).Invoke(
                null, [_context, AuditModel.KeyOf(target)!.Name, fields, ids.ToArray(), TenantOf(target, tenantId), cancellationToken])!;
            foreach (var (id, values) in rows)
            {
                facts[id] = [.. fields.Zip(values)
                    .Where(pair => pair.Second is not null)
                    .Select(pair => new AuditFactResponse(type, pair.First.Name, JsonSerializer.SerializeToElement(pair.Second, JsonSerializerOptions.Web)))];
            }
        }

        return facts;
    }

    private static async Task<Dictionary<Guid, object?[]>> FactsOfAsync<TEntity>(
        DbContext context, string key, IReadOnlyList<IProperty> fields, Guid[] ids, Guid? tenantId, CancellationToken cancellationToken)
        where TEntity : class
    {
        var rows = await Rows<TEntity>(context, tenantId)
            .Where(row => ids.Contains(EF.Property<Guid>(row, key)))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(
            row => (Guid)context.Entry(row).Property(key).CurrentValue!,
            row => fields.Select(field => context.Entry(row).Property(field.Name).CurrentValue).ToArray());
    }

    /// <summary>O nome que o registro toma emprestado de quem ele aponta (<c>LabelFrom</c>): o arquivo do anexo.</summary>
    private string? BorrowedLabel(string type, List<AuditChangeResponse> changes) =>
        model.EntityOf(_context!.Model, type) is { } entity && model.LabelReferenceOf(entity) is { } field
        && changes.FirstOrDefault(change => change.Field == field) is { } reference
            ? reference.AfterLabel ?? reference.BeforeLabel
            : null;

    /// <summary>
    /// O nome de cada registro: o de hoje, lido da tabela dele (também dos excluídos que ficam guardados), e,
    /// para o que já saiu de vez, o último que a trilha guardou.
    /// </summary>
    private async Task<Dictionary<Guid, string>> LabelsAsync(IEntityType target, Guid[] ids, Guid tenantId, CancellationToken cancellationToken)
    {
        var key = AuditModel.KeyOf(target)!;
        var label = model.LabelOf(target)!;
        var names = await (Task<Dictionary<Guid, string>>)LabelsMethod.MakeGenericMethod(target.ClrType).Invoke(
            null, [_context, key.Name, label.Name, ids, TenantOf(target, tenantId), cancellationToken])!;

        var missing = ids.Where(id => !names.ContainsKey(id)).Select(id => id.ToString()).ToArray();
        if (missing.Length > 0 && model.IsAudited(target))
        {
            var type = model.NameOf(target.ClrType);
            var kept = await db.AuditEntries.AsNoTracking()
                .Where(entry => entry.TenantId == tenantId && entry.EntityType == type && missing.Contains(entry.EntityId) && entry.EntityLabel != null)
                .OrderByDescending(entry => entry.OccurredAt)
                .Select(entry => new { entry.EntityId, entry.EntityLabel })
                .ToListAsync(cancellationToken);
            foreach (var row in kept)
            {
                names.TryAdd(Guid.Parse(row.EntityId), row.EntityLabel!);
            }
        }

        return names;
    }

    private static async Task<Dictionary<Guid, string>> LabelsOfAsync<TEntity>(
        DbContext context, string key, string label, Guid[] ids, Guid? tenantId, CancellationToken cancellationToken)
        where TEntity : class
    {
        var rows = await Rows<TEntity>(context, tenantId)
            .Where(row => ids.Contains(EF.Property<Guid>(row, key)))
            .Select(row => new { Id = EF.Property<Guid>(row, key), Label = EF.Property<string?>(row, label) })
            .ToListAsync(cancellationToken);
        return rows.Where(row => row.Label is { Length: > 0 }).ToDictionary(row => row.Id, row => row.Label!);
    }

    private static IQueryable<string> IdsOf<TEntity>(DbContext context, string key, string parentKey, bool nullable, Guid parentId, Guid? tenantId)
        where TEntity : class
    {
        var rows = Rows<TEntity>(context, tenantId);
        rows = nullable
            ? rows.Where(row => EF.Property<Guid?>(row, parentKey) == parentId)
            : rows.Where(row => EF.Property<Guid>(row, parentKey) == parentId);
        return rows.Select(row => EF.Property<Guid>(row, key).ToString());
    }

    /// <summary>
    /// As linhas do tipo, inclusive as excluídas que ficam guardadas. Sem os filtros do modelo, a empresa é
    /// conferida aqui, à mão; tipo que não é de uma empresa mantém os filtros dele.
    /// </summary>
    private static IQueryable<TEntity> Rows<TEntity>(DbContext context, Guid? tenantId)
        where TEntity : class
    {
        var rows = context.Set<TEntity>().AsNoTracking();
        return tenantId is { } tenant
            ? rows.IgnoreQueryFilters().Where(row => EF.Property<Guid>(row, nameof(ITenantOwned.TenantId)) == tenant)
            : rows;
    }

    private static Guid? TenantOf(IEntityType entityType, Guid tenantId) =>
        typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType) ? tenantId : null;

    private static Guid? IdOf(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.String } text && text.TryGetGuid(out var id) ? id : null;

    // Quem fez, quem responde, quem recebeu: o campo que não aponta para um registro do modelo e termina assim.
    private static bool LooksLikePerson(string field) =>
        field.EndsWith("Id", StringComparison.Ordinal) || field.EndsWith("By", StringComparison.Ordinal);

    private static Expression<Func<AuditEntry, bool>> Or(Expression<Func<AuditEntry, bool>> left, Expression<Func<AuditEntry, bool>> right) =>
        Expression.Lambda<Func<AuditEntry, bool>>(
            Expression.OrElse(left.Body, new Rebind(right.Parameters[0], left.Parameters[0]).Visit(right.Body)),
            left.Parameters);

    internal static Expression<Func<AuditEntry, bool>> Either(Expression<Func<AuditEntry, bool>> left, Expression<Func<AuditEntry, bool>>? right) =>
        right is null ? left : Or(left, right);

    private static MethodInfo Method(string name) =>
        typeof(AuditReferences).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    private sealed class Rebind(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
