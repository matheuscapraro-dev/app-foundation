using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Audit;

/// <summary>
/// Grava a trilha de auditoria de tudo o que o contexto vai salvar, na mesma transação: uma linha por
/// registro criado, alterado ou excluído, com o campo, o valor de antes e o de depois, quem fez e
/// quando. O caso de uso não chama nada. Registre por último, depois dos interceptores que ainda mexem
/// nas entidades (o carimbo, os do app): o que mudar depois dele não entra na trilha.
/// </summary>
/// <remarks>
/// Só vê o que passa pelo <c>ChangeTracker</c>. <c>ExecuteUpdate</c>, <c>ExecuteDelete</c> e SQL direto
/// ficam de fora: quem usa registra a ação pelo <see cref="AuditTrail"/>.
/// </remarks>
public sealed class AuditInterceptor(
    IOptions<AuditOptions> options,
    AuditModel model,
    AuditScope scope,
    IAuditActorProvider actors,
    ITenantContext tenantContext,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    // Quantos níveis a raiz sobe: bem acima do que um agregado tem, e para uma volta na configuração não prender.
    private const int MaxRootDepth = 8;

    // As linhas desta gravação, até ela entrar ou falhar.
    private readonly List<AuditEntry> _pending = [];

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Committed();
        return base.SavedChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Committed();
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Discard(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Discard(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Discard(eventData.Context);
        base.SaveChangesCanceled(eventData);
    }

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Discard(eventData.Context);
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Committed()
    {
        AuditTelemetry.Recorded.Add(_pending.Count);
        _pending.Clear();
    }

    /// <summary>
    /// A gravação não entrou: as linhas dela saem do contexto. Sem isso, a nova tentativa gravaria a mesma
    /// mudança duas vezes, e uma gravação abandonada deixaria a linha para a próxima.
    /// </summary>
    private void Discard(DbContext? context)
    {
        if (context is not null)
        {
            foreach (var line in _pending)
            {
                var entry = context.Entry(line);
                if (entry.State == EntityState.Added)
                {
                    entry.State = EntityState.Detached;
                }
            }
        }

        _pending.Clear();
    }

    private void Record(DbContext? context)
    {
        var settings = options.Value;
        if (context is null || !settings.Enabled)
        {
            return;
        }

        // Sobra de uma gravação que nem chegou ao fim (outro interceptor lançou antes do banco).
        Discard(context);

        // Uma leitura só do que está rastreado: cada Entries() procura mudanças de novo.
        var tracked = context.ChangeTracker.Entries().ToList();
        if (tracked.Any(entry => entry.Entity is AuditEntry && entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("A trilha de auditoria só aceita inserção: uma linha gravada não muda nem sai.");
        }

        if (scope.Mode == AuditMode.Off)
        {
            return;
        }

        var changed = tracked
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && entry.Entity is not AuditEntry)
            .ToList();
        if (changed.Count == 0)
        {
            return;
        }

        var index = new TrackedIndex(tracked);
        var drafts = Collect(changed, index, settings);
        if (drafts.Count == 0)
        {
            return;
        }

        if (context.Model.FindEntityType(typeof(AuditEntry)) is null)
        {
            throw new InvalidOperationException(
                "A auditoria está ligada, mas a tabela não está no modelo: chame modelBuilder.AddFoundationAudit() no contexto.");
        }

        var actor = scope.Actor ?? actors.Current;
        var now = timeProvider.GetUtcNow();
        var batch = Guid.CreateVersion7();
        var traceId = Activity.Current?.TraceId.ToString();
        var sequence = 0;

        foreach (var draft in drafts)
        {
            if (Target(draft.Entry, index, settings) is not { } target)
            {
                continue;
            }

            // O resumo (cargas) guarda que o registro nasceu, mudou ou saiu, sem campo a campo.
            var changes = scope.Mode == AuditMode.Summary ? "[]" : draft.Changes.ToJson();
            var tenantId = draft.Entry.Entity is ITenantOwned owned && owned.TenantId != Guid.Empty ? owned.TenantId : tenantContext.TenantId;
            var line = new AuditEntry(tenantId, now, batch, sequence++, draft.Operation, target, changes, actor, traceId);
            context.Add(line);
            _pending.Add(line);
        }
    }

    private List<Draft> Collect(List<EntityEntry> changed, TrackedIndex index, AuditOptions settings)
    {
        var drafts = new Dictionary<object, Draft>(ReferenceEqualityComparer.Instance);
        var ordered = new List<Draft>();

        Draft? DraftOf(EntityEntry owner)
        {
            if (drafts.TryGetValue(owner.Entity, out var existing))
            {
                return existing;
            }

            if (!model.IsAudited(owner.Metadata))
            {
                return null;
            }

            var draft = new Draft(owner, OperationOf(owner), new ChangeSet(settings.MaxTextLength));
            drafts[owner.Entity] = draft;
            ordered.Add(draft);
            return draft;
        }

        foreach (var entry in changed)
        {
            if (!entry.Metadata.IsOwned())
            {
                if (DraftOf(entry) is { } draft)
                {
                    // A exclusão lógica guarda o retrato do registro, como a de quem sai do banco; a restauração,
                    // só o que mudou para ele voltar (a oportunidade que volta sem a pessoa que saiu).
                    var state = draft.Operation == AuditOperation.Deleted ? EntityState.Deleted : entry.State;
                    Scalars(draft.Changes, entry.Properties, entry.ComplexProperties, entry, state, prefix: string.Empty);
                }

                continue;
            }

            // Parte de outro registro (valor composto, linha de uma lista dele): a mudança é do dono.
            if (index.OwnerOf(entry) is not var (owner, path, inCollection) || DraftOf(owner) is not { } ownerDraft)
            {
                continue;
            }

            if (inCollection)
            {
                var before = entry.State == EntityState.Added ? null : Snapshot(entry, original: true);
                var after = entry.State == EntityState.Deleted ? null : Snapshot(entry, original: false);
                ownerDraft.Changes.Add(path, before, after, masked: false);
            }
            else
            {
                Scalars(ownerDraft.Changes, entry.Properties, entry.ComplexProperties, entry, entry.State, path + ".");
            }
        }

        // Alterado sem campo que interesse (só o carimbo, só um campo fora da trilha) não vira linha.
        return [.. ordered.Where(draft => draft.Operation != AuditOperation.Updated || !draft.Changes.IsEmpty)];
    }

    private static AuditOperation OperationOf(EntityEntry entry)
    {
        switch (entry.State)
        {
            case EntityState.Added:
                return AuditOperation.Created;
            case EntityState.Deleted:
                return AuditOperation.Deleted;
        }

        if (entry.Entity is ISoftDeletable)
        {
            var deletedAt = entry.Property(nameof(ISoftDeletable.DeletedAt));
            if (deletedAt.IsModified && (deletedAt.OriginalValue is null) != (deletedAt.CurrentValue is null))
            {
                return deletedAt.CurrentValue is null ? AuditOperation.Restored : AuditOperation.Deleted;
            }
        }

        return AuditOperation.Updated;
    }

    private void Scalars(
        ChangeSet changes,
        IEnumerable<PropertyEntry> properties,
        IEnumerable<ComplexPropertyEntry> complexProperties,
        EntityEntry entry,
        EntityState state,
        string prefix)
    {
        foreach (var property in properties)
        {
            var rule = model.RuleOf(property.Metadata, entry.Metadata);
            if (rule == PropertyRule.Skip)
            {
                continue;
            }

            var field = prefix + property.Metadata.Name;
            var masked = rule == PropertyRule.Mask;
            var unfold = rule == PropertyRule.Unfold ? model.UnfoldingOf(property.Metadata, entry.Metadata) : null;
            switch (state)
            {
                case EntityState.Added when property.CurrentValue is not null:
                    changes.Add(field, null, property.CurrentValue, masked, unfold);
                    break;
                case EntityState.Deleted when property.OriginalValue is not null:
                    changes.Add(field, property.OriginalValue, null, masked, unfold);
                    break;
                case EntityState.Modified when property.IsModified
                    && !property.Metadata.GetValueComparer().Equals(property.OriginalValue, property.CurrentValue):
                    changes.Add(field, property.OriginalValue, property.CurrentValue, masked, unfold);
                    break;
            }
        }

        foreach (var complex in complexProperties)
        {
            Scalars(changes, complex.Properties, complex.ComplexProperties, entry, state, prefix + complex.Metadata.Name + ".");
        }
    }

    /// <summary>A linha de uma lista do dono, inteira, como estava ou como ficou.</summary>
    private Dictionary<string, object?> Snapshot(EntityEntry entry, bool original)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in entry.Properties)
        {
            switch (model.RuleOf(property.Metadata, entry.Metadata))
            {
                case PropertyRule.Audit:
                    values[property.Metadata.Name] = original ? property.OriginalValue : property.CurrentValue;
                    break;
                case PropertyRule.Mask:
                    values[property.Metadata.Name] = "***";
                    break;
            }
        }

        return values;
    }

    private AuditTarget? Target(EntityEntry entry, TrackedIndex index, AuditOptions settings)
    {
        var key = entry.Metadata.FindPrimaryKey()!;
        // Chave que o banco ainda vai gerar não identifica nada: fica sem linha.
        if (key.Properties.Any(property => entry.Property(property.Name).IsTemporary))
        {
            return null;
        }

        var type = settings.NameOf(entry.Metadata.ClrType);
        var id = IdOf(entry, key);
        var label = model.LabelOf(entry.Metadata) is { } labelProperty ? ValueOf(entry, labelProperty.Name) as string : null;
        return RootOf(entry, index, settings) is var (rootType, rootId)
            ? new AuditTarget(type, id, settings.NameOf(rootType), Cut(TrackedIndex.KeyText([rootId])), label)
            : AuditTarget.Of(type, id, label);
    }

    /// <summary>
    /// O registro maior a que este pertence, subindo de dono em dono (a etapa, o plano, o pedido); nulo quando
    /// ele é a própria raiz. Sobe pelo que está rastreado, que é como um agregado é gravado, sem ir ao banco: o
    /// dono que ninguém carregou é onde a subida para.
    /// </summary>
    private static (Type Type, object Id)? RootOf(EntityEntry entry, TrackedIndex index, AuditOptions settings)
    {
        var root = ParentOf(entry, settings.RulesFor(entry.Metadata.ClrType));
        for (var depth = 1; depth < MaxRootDepth && root is var (type, id); depth++)
        {
            if (settings.RulesFor(type)?.RootKeyProperty is null
                || index.Find(type, id) is not { } parent
                || ParentOf(parent, settings.RulesFor(type)) is not { } next)
            {
                break;
            }

            root = next;
        }

        return root;
    }

    /// <summary>O dono direto deste registro, pelo que o app disse em <c>PartOf</c>.</summary>
    private static (Type Type, object Id)? ParentOf(EntityEntry entry, AuditEntityRules? rules)
    {
        if (rules?.RootKeyProperty is not { } rootKey
            || entry.Metadata.FindProperty(rootKey) is null
            || ValueOf(entry, rootKey) is not { } value)
        {
            return null;
        }

        if (rules.RootReference is { } resolve)
        {
            return value is string reference && resolve(reference) is { } root ? (root.Type, root.Id) : null;
        }

        return rules.RootType is { } rootType ? (rootType, value) : null;
    }

    private static object? ValueOf(EntityEntry entry, string property)
    {
        var value = entry.Property(property);
        return entry.State == EntityState.Deleted ? value.OriginalValue : value.CurrentValue ?? value.OriginalValue;
    }

    /// <summary>O id de um registro como a trilha o escreve (a chave composta, separada por barra).</summary>
    internal static string IdOf(EntityEntry entry, IKey key) =>
        Cut(TrackedIndex.KeyText(key.Properties.Select(property => ValueOf(entry, property.Name))));

    /// <summary>O id cabe na coluna mesmo quando vem de fora (um caminho de arquivo comprido).</summary>
    internal static string Cut(string text) => text.Length > AuditEntry.MaxIdLength ? text[..AuditEntry.MaxIdLength] : text;

    private sealed record Draft(EntityEntry Entry, AuditOperation Operation, ChangeSet Changes);

    /// <summary>Os registros rastreados pela chave, para achar o dono de um valor composto ou de uma parte.</summary>
    private sealed class TrackedIndex(List<EntityEntry> tracked)
    {
        private Dictionary<(IEntityType, string), EntityEntry>? _byKey;

        public (EntityEntry Owner, string Path, bool InCollection)? OwnerOf(EntityEntry entry)
        {
            var path = string.Empty;
            var inCollection = false;
            var current = entry;
            while (current.Metadata.FindOwnership() is { } ownership)
            {
                var navigation = ownership.PrincipalToDependent?.Name ?? current.Metadata.ClrType.Name;
                path = path.Length == 0 ? navigation : navigation + "." + path;
                inCollection |= !ownership.IsUnique;

                var dependent = current;
                var key = KeyText(ownership.Properties.Select(property => ValueOf(dependent, property.Name)));
                if (!ByKey().TryGetValue((ownership.PrincipalEntityType.GetRootType(), key), out var principal))
                {
                    return null;
                }

                current = principal;
            }

            return (current, path, inCollection);
        }

        public EntityEntry? Find(Type type, object id) =>
            tracked.Count > 0 && tracked[0].Context.Model.FindEntityType(type) is { } entityType
                ? ByKey().GetValueOrDefault((entityType.GetRootType(), KeyText([id])))
                : null;

        public static string KeyText(IEnumerable<object?> values) =>
            string.Join('/', values.Select(value => Convert.ToString(value, CultureInfo.InvariantCulture)));

        private Dictionary<(IEntityType, string), EntityEntry> ByKey()
        {
            if (_byKey is not null)
            {
                return _byKey;
            }

            _byKey = [];
            foreach (var entry in tracked)
            {
                if (entry.Metadata.FindPrimaryKey() is { } key)
                {
                    _byKey[(entry.Metadata.GetRootType(), KeyText(key.Properties.Select(property => ValueOf(entry, property.Name))))] = entry;
                }
            }

            return _byKey;
        }
    }
}
