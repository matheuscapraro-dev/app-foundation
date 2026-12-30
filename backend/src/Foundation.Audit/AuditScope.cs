using Foundation.Application;

namespace Foundation.Audit;

/// <summary>Quanto a trilha guarda no escopo atual.</summary>
public enum AuditMode
{
    /// <summary>Campo a campo, com antes e depois.</summary>
    Full,

    /// <summary>Só que o registro nasceu, mudou ou saiu: para cargas, que mexem em milhares de linhas.</summary>
    Summary,

    /// <summary>Nada. Só onde a mudança não é de ninguém (reconstruir uma projeção, um índice).</summary>
    Off,
}

/// <summary>Quem está agindo agora, para a trilha. O app troca o padrão quando o autor não sai do <see cref="ICurrentActor"/>.</summary>
public interface IAuditActorProvider
{
    AuditActor Current { get; }
}

/// <summary>
/// O nome da pessoa, para a linha continuar legível depois que ela mudar de nome ou sair. O padrão lê
/// da tabela de usuários da identidade da plataforma; o app que guarda as pessoas em outro lugar registra o
/// seu. Sem nenhum dos dois, a linha guarda só o id.
/// </summary>
public interface IAuditPersonNames
{
    /// <summary>O nome como está agora, ou nulo quando a pessoa não é conhecida.</summary>
    string? NameOf(Guid personId);
}

/// <summary>
/// O padrão: o autor do escopo (<see cref="ActorScope"/>: o Assistente a pedido de alguém, outro app, quem
/// causou o evento que o worker trata) ou a pessoa do <see cref="ICurrentActor"/>, com o nome quando o
/// app sabe dizer (<see cref="IAuditPersonNames"/>), ou o sistema quando não há ninguém.
/// </summary>
/// <param name="names">
/// Pedido só no primeiro uso: quem responde costuma ler do contexto, e é o contexto que cria o
/// interceptor que pede este serviço.
/// </param>
internal sealed class CurrentActorAuditProvider(ICurrentActor actor, Func<IAuditPersonNames?>? names = null, ActorScope? actors = null) : IAuditActorProvider
{
    // O nome é lido uma vez por pessoa no escopo, não a cada gravação.
    private (Guid PersonId, string? Name)? _known;

    public AuditActor Current
    {
        get
        {
            var stamp = actors?.CurrentOr(actor) ?? (actor.UserId is { } userId ? ActorStamp.Person(userId) : null);
            if (stamp is null)
            {
                return AuditActor.System;
            }

            return new AuditActor(stamp.Kind, stamp.UserId, stamp.Name ?? NameOf(stamp.UserId), stamp.Origin);
        }
    }

    private string? NameOf(Guid? personId)
    {
        if (personId is not { } id)
        {
            return null;
        }

        if (_known is not { } known || known.PersonId != id)
        {
            _known = known = (id, names?.Invoke()?.NameOf(id));
        }

        return known.Name;
    }
}

/// <summary>
/// O que vale para a auditoria no escopo (a requisição, o item que o worker processa): o autor, quando
/// não é quem o <see cref="IAuditActorProvider"/> diria, e quanto guardar.
/// </summary>
/// <example>
/// <code>
/// using (audit.ActAs(new AuditActor(AuditActorKinds.Automation, ownerId, Origin: "follow-up")))
/// {
///     await db.SaveChangesAsync(cancellationToken);
/// }
/// </code>
/// </example>
public sealed class AuditScope
{
    public AuditMode Mode { get; private set; } = AuditMode.Full;

    /// <summary>O autor dado ao escopo; nulo deixa o <see cref="IAuditActorProvider"/> responder.</summary>
    public AuditActor? Actor { get; private set; }

    /// <summary>Troca o autor até o descarte (o worker agindo por causa de alguém, uma rotina, uma carga).</summary>
    public IDisposable ActAs(AuditActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var previous = Actor;
        Actor = actor;
        return new Restore(() => Actor = previous);
    }

    /// <summary>Troca quanto a trilha guarda até o descarte.</summary>
    public IDisposable Use(AuditMode mode)
    {
        var previous = Mode;
        Mode = mode;
        return new Restore(() => Mode = previous);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        private Action? _undo = undo;

        public void Dispose()
        {
            _undo?.Invoke();
            _undo = null;
        }
    }
}
