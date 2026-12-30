using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Persistence;

/// <summary>Entrega um evento a todos os <see cref="IDomainEventHandler{TEvent}"/> do tipo dele.</summary>
internal static class DomainEventDispatcher
{
    private static readonly ConcurrentDictionary<Type, Invoker> Invokers = new();

    public static Task DispatchAsync(
        IServiceProvider services,
        IDomainEvent domainEvent,
        CancellationToken cancellationToken)
    {
        var invoker = Invokers.GetOrAdd(
            domainEvent.GetType(),
            static eventType => (Invoker)Activator.CreateInstance(typeof(Invoker<>).MakeGenericType(eventType))!);

        return invoker.InvokeAsync(services, domainEvent, cancellationToken);
    }

    private abstract class Invoker
    {
        public abstract Task InvokeAsync(
            IServiceProvider services,
            IDomainEvent domainEvent,
            CancellationToken cancellationToken);
    }

    private sealed class Invoker<TEvent> : Invoker
        where TEvent : IDomainEvent
    {
        public override async Task InvokeAsync(
            IServiceProvider services,
            IDomainEvent domainEvent,
            CancellationToken cancellationToken)
        {
            foreach (var handler in services.GetServices<IDomainEventHandler<TEvent>>())
            {
                await handler.Handle((TEvent)domainEvent, cancellationToken);
            }
        }
    }
}
