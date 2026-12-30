using Foundation.Domain;

namespace Foundation.Application;

/// <summary>
/// Reage a um evento de domínio depois que a transação que o gerou foi confirmada. A entrega é
/// "pelo menos uma vez" (via outbox), então o handler precisa ser idempotente. A ordem é a dos
/// acontecimentos na prática, mas não é garantia: com mais de um processo entregando, eventos de
/// transações diferentes podem se cruzar. O handler não deve depender de ter visto o evento anterior.
/// </summary>
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task Handle(TEvent domainEvent, CancellationToken cancellationToken);
}
