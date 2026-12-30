namespace Foundation.Application;

/// <summary>Os tipos de autor. Texto estável: vai para o banco e para a tela.</summary>
public static class ActorKinds
{
    /// <summary>Uma pessoa, na tela.</summary>
    public const string Person = "person";

    /// <summary>Um agente de IA, em geral a pedido de alguém (<see cref="ActorStamp.Origin"/> diz qual).</summary>
    public const string Agent = "agent";

    /// <summary>Uma automação ou rotina configurada pela equipe.</summary>
    public const string Automation = "automation";

    /// <summary>Outro app ou serviço de fora.</summary>
    public const string Integration = "integration";

    /// <summary>O próprio app, em trabalho de fundo.</summary>
    public const string System = "system";

    /// <summary>Uma carga de dados (migração, planilha).</summary>
    public const string Import = "import";
}

/// <summary>
/// Quem está agindo, com o tipo e por onde veio: o que o <see cref="ICurrentActor"/> sozinho não diz.
/// Viaja com o evento de domínio até quem o trata, para a consequência não ficar sem autor.
/// </summary>
/// <param name="Kind">Um dos <see cref="ActorKinds"/>.</param>
/// <param name="UserId">A pessoa, ou a pessoa em nome de quem se age; nulo quando não há.</param>
/// <param name="Name">O nome como estava, quando quem carimba já sabe.</param>
/// <param name="Origin">Por onde veio quando não foi a tela: o agente, o app ou a rotina.</param>
public sealed record ActorStamp(string Kind, Guid? UserId = null, string? Name = null, string? Origin = null)
{
    public static ActorStamp Person(Guid userId) => new(ActorKinds.Person, userId);

    /// <summary>Uma rotina do app, pelo nome que a pessoa reconhece ("Limpeza de arquivos").</summary>
    public static ActorStamp Routine(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new ActorStamp(ActorKinds.Automation, Origin: name);
    }

    /// <summary>
    /// Como quem trata o evento assina o que grava. A reação ao que uma pessoa fez na tela é do sistema
    /// (ninguém pediu a consequência), com a pessoa guardada como causa; a reação ao que um agente ou
    /// outro app pediu continua em nome dele.
    /// </summary>
    public ActorStamp AsCause() => Kind == ActorKinds.Person ? this with { Kind = ActorKinds.System } : this;
}

/// <summary>
/// Uma porta de entrada que sabe dizer quem age por ela (o <c>/mcp</c>, a chamada de outro app). Devolve
/// nulo quando a requisição não é dela.
/// </summary>
public interface IActorSource
{
    ActorStamp? Current { get; }
}

/// <summary>
/// Quem age no escopo (a requisição, o evento que o worker trata), quando não é simplesmente a pessoa
/// logada: o autor assumido com <see cref="Assume"/> ou, sem ele, o que uma porta de entrada disser
/// (<see cref="IActorSource"/>). Nulo deixa o <see cref="ICurrentActor"/> responder.
/// </summary>
public sealed class ActorScope(IEnumerable<IActorSource> sources)
{
    private readonly IActorSource[] _sources = [.. sources];
    private ActorStamp? _assumed;

    public ActorStamp? Current
    {
        get
        {
            if (_assumed is not null)
            {
                return _assumed;
            }

            foreach (var source in _sources)
            {
                if (source.Current is { } stamp)
                {
                    return stamp;
                }
            }

            return null;
        }
    }

    /// <summary>O autor do escopo, ou a pessoa logada, ou ninguém (trabalho do sistema).</summary>
    public ActorStamp? CurrentOr(ICurrentActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return Current ?? (actor.UserId is { } userId ? ActorStamp.Person(userId) : null);
    }

    /// <summary>Assume um autor até o descarte: o worker tratando o evento que alguém causou.</summary>
    public IDisposable Assume(ActorStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        var previous = _assumed;
        _assumed = stamp;
        return new Restore(() => _assumed = previous);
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
