namespace Foundation.Domain;

public abstract class Entity
{
    /// <summary>
    /// UUID v7: ordenável por tempo (em milissegundos), o que mantém os índices do Postgres compactos.
    /// Dois ids criados no mesmo milissegundo saem em ordem aleatória: não use o id para ordenar eventos.
    /// </summary>
    public Guid Id { get; protected init; } = Guid.CreateVersion7();
}

/// <summary>
/// Raiz de agregado. Eventos levantados aqui são gravados na outbox na mesma transação do
/// SaveChanges e entregues depois aos handlers.
/// </summary>
public abstract class AggregateRoot : Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
