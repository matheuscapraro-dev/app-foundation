using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Audit;

/// <summary>Um tipo de registro que volta pela auditoria: quem pode e o caso de uso do app que traz de volta.</summary>
/// <param name="Permission">A permissão para restaurar; em geral, a mesma de excluir.</param>
internal sealed record AuditRestore(Type EntityType, string Permission, Func<IServiceProvider, Guid, CancellationToken, Task<Result>> Run);

public static class AuditRestoreDependencyInjection
{
    /// <summary>
    /// O registro excluído deste tipo pode ser restaurado pela auditoria: a linha da exclusão diz que dá
    /// (<see cref="AuditEntryResponse.Restorable"/>), e a rota <c>POST /audit/{tipo}/{id}/restore</c> chama
    /// <paramref name="run"/>, o caso de uso do app, com as regras dele (o que precisa existir para ele voltar).
    /// </summary>
    /// <param name="permission">Quem pode restaurar; em geral, a mesma permissão de excluir.</param>
    public static IServiceCollection AddAuditRestore<TEntity>(
        this IServiceCollection services, string permission, Func<IServiceProvider, Guid, CancellationToken, Task<Result>> run)
        where TEntity : Entity, ISoftDeletable
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        ArgumentNullException.ThrowIfNull(run);
        services.AddSingleton(new AuditRestore(typeof(TEntity), permission, run));
        services.TryAddScoped<AuditRestorer>();
        return services;
    }
}

public static class AuditRestoreErrors
{
    /// <summary>O tipo não volta pela auditoria, ou o registro não está excluído.</summary>
    public static readonly Error NotRestorable = Error.NotFound("audit.not_restorable", "Este registro não pode ser restaurado.");

    public static readonly Error Forbidden = Error.Forbidden("audit.restore_forbidden", "Você não pode restaurar este registro.");
}

/// <summary>Diz quais linhas da trilha são de um registro que ainda dá para trazer de volta, e o traz.</summary>
public sealed class AuditRestorer
{
    private static readonly MethodInfo DeletedMethod =
        typeof(AuditRestorer).GetMethod(nameof(StillDeletedAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly DbContext _context;
    private readonly IServiceProvider _services;
    private readonly Dictionary<string, AuditRestore> _byName;

    public AuditRestorer(IAuditDbContext db, AuditModel model, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(model);
        _context = db as DbContext ?? throw new InvalidOperationException("Audit: o IAuditDbContext precisa ser um DbContext.");
        _services = services;
        _byName = services.GetServices<AuditRestore>().ToDictionary(restore => model.NameOf(restore.EntityType), StringComparer.Ordinal);
    }

    /// <summary>
    /// As linhas com <see cref="AuditEntryResponse.Restorable"/> dito: a exclusão mais nova de um registro que continua
    /// excluído, de um tipo que quem lê pode restaurar.
    /// </summary>
    /// <param name="allowed">Se quem lê tem a permissão.</param>
    public async Task<IReadOnlyList<AuditEntryResponse>> MarkAsync(
        IReadOnlyList<AuditEntryResponse> entries, Func<string, bool> allowed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(allowed);

        // Da mais nova para a mais antiga: de um registro excluído duas vezes, só a última exclusão restaura.
        var latest = entries
            .Where(entry => entry.Operation == AuditOperation.Deleted && _byName.ContainsKey(entry.EntityType) && Guid.TryParse(entry.EntityId, out _))
            .DistinctBy(entry => (entry.EntityType, entry.EntityId))
            .GroupBy(entry => entry.EntityType, StringComparer.Ordinal);
        var restorable = new HashSet<Guid>();
        foreach (var group in latest)
        {
            var restore = _byName[group.Key];
            if (!allowed(restore.Permission))
            {
                continue;
            }

            var ids = group.Select(entry => Guid.Parse(entry.EntityId)).ToArray();
            var deleted = await (Task<List<Guid>>)DeletedMethod.MakeGenericMethod(restore.EntityType).Invoke(null, [_context, ids, cancellationToken])!;
            restorable.UnionWith(group.Where(entry => deleted.Contains(Guid.Parse(entry.EntityId))).Select(entry => entry.Id));
        }

        return restorable.Count == 0 ? entries : [.. entries.Select(entry => restorable.Contains(entry.Id) ? entry with { Restorable = true } : entry)];
    }

    /// <summary>Restaura o registro pelo caso de uso do app, se quem pede pode.</summary>
    public async Task<Result> RestoreAsync(string entityType, Guid id, Func<string, bool> allowed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        if (!_byName.TryGetValue(entityType, out var restore))
        {
            return AuditRestoreErrors.NotRestorable;
        }

        return allowed(restore.Permission) ? await restore.Run(_services, id, cancellationToken) : AuditRestoreErrors.Forbidden;
    }

    // O filtro de empresa continua valendo: só o dos excluídos sai.
    private static Task<List<Guid>> StillDeletedAsync<TEntity>(DbContext context, Guid[] ids, CancellationToken cancellationToken)
        where TEntity : Entity, ISoftDeletable =>
        context.Set<TEntity>().IgnoreQueryFilters(QueryFilters.DeletedOnly).AsNoTracking()
            .Where(entity => ids.Contains(entity.Id) && entity.DeletedAt != null)
            .Select(entity => entity.Id)
            .ToListAsync(cancellationToken);
}
