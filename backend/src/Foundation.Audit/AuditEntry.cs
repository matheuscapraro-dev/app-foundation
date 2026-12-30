using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Audit;

/// <summary>O que aconteceu com o registro.</summary>
public enum AuditOperation
{
    Created,
    Updated,
    Deleted,

    /// <summary>Uma ação que não muda dado (exportar, revelar, enviar), gravada pelo <see cref="AuditTrail"/>.</summary>
    Action,

    /// <summary>
    /// Voltou de uma exclusão lógica (<see cref="ISoftDeletable"/>). A exclusão lógica entra como
    /// <see cref="Deleted"/>, com o retrato do registro, igual à de quem sai do banco.
    /// </summary>
    Restored,
}

/// <summary>Os tipos de autor. Texto estável: vai para o banco e para a tela.</summary>
public static class AuditActorKinds
{
    /// <summary>Uma pessoa, na tela.</summary>
    public const string Person = ActorKinds.Person;

    /// <summary>Um agente de IA, em geral a pedido de alguém (<see cref="AuditActor.Origin"/> diz qual).</summary>
    public const string Agent = ActorKinds.Agent;

    /// <summary>Uma automação ou rotina configurada pela equipe.</summary>
    public const string Automation = ActorKinds.Automation;

    /// <summary>Outro app ou serviço de fora.</summary>
    public const string Integration = ActorKinds.Integration;

    /// <summary>O próprio app, em trabalho de fundo.</summary>
    public const string System = ActorKinds.System;

    /// <summary>Uma carga de dados (migração, planilha).</summary>
    public const string Import = ActorKinds.Import;
}

/// <summary>Quem fez a mudança, como fica gravado.</summary>
/// <param name="Kind">Um dos <see cref="AuditActorKinds"/>.</param>
/// <param name="Id">A pessoa (ou a pessoa em nome de quem se agiu); nulo quando não há.</param>
/// <param name="Name">O nome como estava no momento, para sobreviver à saída da pessoa.</param>
/// <param name="Origin">Por onde veio quando não foi a tela: o agente, o app ou a rotina.</param>
public sealed record AuditActor(string Kind, Guid? Id, string? Name = null, string? Origin = null)
{
    public static AuditActor System { get; } = new(AuditActorKinds.System, null);
}

/// <summary>
/// Uma linha da trilha de auditoria: só de inserção. Não tem chave estrangeira para o registro, de
/// propósito, para continuar existindo depois que ele é apagado.
/// </summary>
[NotAudited]
public sealed class AuditEntry
{
    public const int MaxTypeLength = 100;
    public const int MaxIdLength = 200;
    public const int MaxActionLength = 100;
    public const int MaxReasonLength = 500;
    public const int MaxNameLength = 200;

    private AuditEntry()
    {
    }

    internal AuditEntry(
        Guid? tenantId,
        DateTimeOffset occurredAt,
        Guid batchId,
        int sequence,
        AuditOperation operation,
        AuditTarget target,
        string changes,
        AuditActor actor,
        string? traceId)
    {
        TenantId = tenantId;
        OccurredAt = occurredAt;
        BatchId = batchId;
        Sequence = sequence;
        Operation = operation;
        EntityType = target.EntityType;
        EntityId = target.EntityId;
        RootType = target.RootType;
        RootId = target.RootId;
        EntityLabel = Cut(target.Label, MaxNameLength);
        Changes = changes;
        ActorKind = actor.Kind;
        ActorId = actor.Id;
        ActorName = Cut(actor.Name, MaxNameLength);
        Origin = Cut(actor.Origin, MaxNameLength);
        TraceId = traceId;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    /// <summary>A empresa do registro; nulo no que não é de empresa nenhuma (a conta da pessoa).</summary>
    public Guid? TenantId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Todas as linhas de uma mesma gravação (um <c>SaveChanges</c>) têm o mesmo lote.</summary>
    public Guid BatchId { get; private set; }

    /// <summary>A ordem dentro do lote.</summary>
    public int Sequence { get; private set; }

    public AuditOperation Operation { get; private set; }

    /// <summary>O código da ação (<c>deal.exported</c>), só em <see cref="AuditOperation.Action"/>.</summary>
    public string? Action { get; private set; }

    /// <summary>O nome estável do tipo (<c>deal</c>), não o da classe.</summary>
    public string EntityType { get; private set; } = null!;

    public string EntityId { get; private set; } = null!;

    /// <summary>O registro maior a que este pertence (a venda de um documento); ele mesmo quando é a raiz.</summary>
    public string RootType { get; private set; } = null!;

    public string RootId { get; private set; } = null!;

    /// <summary>
    /// O nome do registro na hora (o título da venda, o nome do arquivo), para a trilha dizer de quem é a linha
    /// sem depender de o registro ainda existir. Nulo quando o registro não tem nome.
    /// </summary>
    public string? EntityLabel { get; private set; }

    /// <summary>JSON: a lista de campos com o valor de antes e o de depois.</summary>
    public string Changes { get; private set; } = "[]";

    /// <summary>JSON livre de uma ação (o que foi exportado, para quem foi enviado).</summary>
    public string? Details { get; private set; }

    public string? Reason { get; private set; }

    public string ActorKind { get; private set; } = AuditActorKinds.System;

    public Guid? ActorId { get; private set; }

    public string? ActorName { get; private set; }

    public string? Origin { get; private set; }

    public string? TraceId { get; private set; }

    internal AuditEntry AsAction(string action, string? reason, string? details)
    {
        Action = action;
        Reason = Cut(reason, MaxReasonLength);
        Details = details;
        return this;
    }

    private static string? Cut(string? text, int length) =>
        text is { Length: > 0 } ? (text.Length > length ? text[..length] : text) : null;
}

/// <summary>O registro de uma linha: ele e a raiz a que pertence.</summary>
internal sealed record AuditTarget(string EntityType, string EntityId, string RootType, string RootId, string? Label = null)
{
    public static AuditTarget Of(string type, string id, string? label = null) => new(type, id, type, id, label);
}
