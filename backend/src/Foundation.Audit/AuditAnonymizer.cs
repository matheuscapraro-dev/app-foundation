using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Audit;

/// <summary>
/// Atende ao pedido de uma pessoa para apagar os dados dela: tira da trilha todo valor do registro, sem tirar a
/// linha. Continua dito quem mexeu, quando e em que campo; os valores, o nome do registro, os detalhes e o motivo
/// saem, e não há volta. É a única mudança que uma linha gravada aceita.
/// </summary>
/// <remarks>
/// Quem decide se pode (o registro já saiu, quem pede tem a permissão) é o caso de uso do app. O que outros
/// registros dizem da pessoa (o título de uma venda, uma nota da empresa) não é daqui.
/// </remarks>
public sealed class AuditAnonymizer(IAuditDbContext db, AuditModel model, AuditTrail trail, ITenantContext tenantContext, SoftDeleteScope deletions)
{
    /// <summary>O código da ação que fica na trilha depois da anonimização.</summary>
    public const string Action = "audit.anonymized";

    /// <summary>
    /// Apaga de vez um registro que já estava excluído e anonimiza a trilha dele, tudo ou nada: o banco e a trilha
    /// deixam de dizer quem era a pessoa na mesma transação.
    /// </summary>
    /// <param name="entity">O registro excluído, carregado do contexto.</param>
    /// <param name="deletedAlong">
    /// Os tipos de registro à parte que saíram com ele e guardavam o id dele (a conversa de um contato): a trilha dos
    /// que foram excluídos também perde os valores.
    /// </param>
    /// <returns>Quantas linhas da trilha perderam os valores.</returns>
    public Task<int> EraseAsync<TEntity>(TEntity entity, IReadOnlyCollection<Type> deletedAlong, CancellationToken cancellationToken)
        where TEntity : Entity, ISoftDeletable
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(deletedAlong);
        if (entity.DeletedAt is null)
        {
            throw new InvalidOperationException("Audit: só se apaga de vez um registro que já foi excluído.");
        }

        return InTransactionAsync(
            async (context, tenantId) =>
            {
                deletions.Purge(entity);
                context.Remove(entity);
                await context.SaveChangesAsync(cancellationToken);

                var along = 0;
                foreach (var type in deletedAlong.Select(model.NameOf))
                {
                    foreach (var id in await DeletedPointingToAsync(context, tenantId, type, entity.Id, cancellationToken))
                    {
                        along += await ClearAsync(context, tenantId, type, id, cancellationToken);
                    }
                }

                return along + await RunAsync(context, tenantId, model.NameOf(typeof(TEntity)), entity.Id, cancellationToken);
            },
            cancellationToken);
    }

    /// <summary>
    /// Anonimiza a trilha do registro e do que pertence a ele, e grava quem pediu. Chame depois de gravar a exclusão
    /// do registro, para a linha dela entrar também, e dentro da mesma transação; sem uma aberta, abre a sua. Para
    /// registro com exclusão lógica, <see cref="EraseAsync"/> faz as duas coisas.
    /// </summary>
    /// <returns>Quantas linhas perderam os valores.</returns>
    public Task<int> AnonymizeAsync<TEntity>(Guid entityId, CancellationToken cancellationToken)
        where TEntity : class =>
        InTransactionAsync(
            (context, tenantId) => RunAsync(context, tenantId, model.NameOf(typeof(TEntity)), entityId, cancellationToken),
            cancellationToken);

    private async Task<int> InTransactionAsync(Func<DbContext, Guid, Task<int>> work, CancellationToken cancellationToken)
    {
        if (tenantContext.TenantId is not { } tenantId)
        {
            throw new InvalidOperationException("Audit: a anonimização precisa de uma empresa no escopo.");
        }

        if (db is not DbContext context)
        {
            throw new InvalidOperationException("Audit: o IAuditDbContext precisa ser um DbContext.");
        }

        if (context.Database.CurrentTransaction is not null)
        {
            return await work(context, tenantId);
        }

        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            var changed = await work(context, tenantId);
            await transaction.CommitAsync(cancellationToken);
            return changed;
        });
    }

    private async Task<int> RunAsync(DbContext context, Guid tenantId, string type, Guid entityId, CancellationToken cancellationToken)
    {
        var id = entityId.ToString();
        var changed = await ClearAsync(context, tenantId, type, id, cancellationToken);

        // O que a própria pessoa fez (o cliente no portal, que também é autor): a linha fica, o nome sai.
        await context.Database.ExecuteSqlAsync(
            Sql(context, "UPDATE {table} SET actor_name = NULL WHERE tenant_id = {0} AND actor_id = {1}", tenantId, entityId),
            cancellationToken);

        trail.Record(Action, type, id);
        await context.SaveChangesAsync(cancellationToken);
        return changed;
    }

    /// <summary>Os registros deste tipo que foram excluídos quando apontavam para o que está saindo.</summary>
    private static Task<List<string>> DeletedPointingToAsync(DbContext context, Guid tenantId, string type, Guid entityId, CancellationToken cancellationToken)
    {
        var id = entityId.ToString();
        return context.Database.SqlQuery<string>(Sql(
            context,
            """
            SELECT DISTINCT entity_id FROM {table}
            WHERE tenant_id = {0} AND entity_type = {1} AND operation = 'Deleted' AND strpos(changes::text, {2}) > 0
            """,
            tenantId, type, id)).ToListAsync(cancellationToken);
    }

    // Do campo fica só o primeiro nome do caminho: o resto pode ser o nome de um item ("Enderecos.Casa da Ana.Rua").
    private static Task<int> ClearAsync(DbContext context, Guid tenantId, string type, string id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            Sql(
                context,
                """
                UPDATE {table} SET
                    entity_label = NULL,
                    details = NULL,
                    reason = NULL,
                    changes = COALESCE((
                        SELECT jsonb_agg(jsonb_build_object('field', part.name, 'masked', true) ORDER BY part.position)
                        FROM (
                            SELECT split_part(item.value ->> 'field', '.', 1) AS name, min(item.position) AS position
                            FROM jsonb_array_elements(changes) WITH ORDINALITY AS item(value, position)
                            GROUP BY 1
                        ) AS part), '[]'::jsonb)
                WHERE tenant_id = {0}
                  AND ((root_type = {1} AND root_id = {2}) OR (entity_type = {1} AND entity_id = {2}))
                """,
                tenantId, type, id),
            cancellationToken);

    // O app escolhe o nome da tabela (a Central usa audit_trail): ele sai do modelo, nunca de um texto fixo.
    private static FormattableString Sql(DbContext context, string sql, params object[] arguments)
    {
        var entity = context.Model.FindEntityType(typeof(AuditEntry))
            ?? throw new InvalidOperationException("Audit: a tabela não está no modelo; chame modelBuilder.AddFoundationAudit().");
        var table = context.GetService<ISqlGenerationHelper>().DelimitIdentifier(entity.GetTableName()!, entity.GetSchema());
        return FormattableStringFactory.Create(sql.Replace("{table}", table, StringComparison.Ordinal), arguments);
    }
}
