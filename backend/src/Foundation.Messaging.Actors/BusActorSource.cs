using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;

namespace Foundation.Messaging.Actors;

/// <summary>
/// O barramento como porta de entrada: o que um consumidor grava é em nome do app que publicou a mensagem
/// (<c>foundation://finance</c> vira <c>finance</c>). Quem fez lá está na auditoria de lá.
/// </summary>
internal sealed class BusActorSource(CurrentMessage message) : IActorSource
{
    private const string Scheme = "foundation://";

    public ActorStamp? Current => message.Value is { Message.Source: { } source }
        ? new ActorStamp(ActorKinds.Integration, Origin: AppOf(source))
        : null;

    internal static string AppOf(string source)
    {
        var name = source.StartsWith(Scheme, StringComparison.Ordinal) ? source[Scheme.Length..] : source;
        var path = name.IndexOf('/', StringComparison.Ordinal);
        return path > 0 ? name[..path] : name;
    }
}

public static class BusActorDependencyInjection
{
    /// <summary>
    /// O que os consumidores do barramento gravam sai assinado pelo app que publicou a mensagem. Já vem com a
    /// equipe compartilhada e com a caixa de avisos; chamar de novo não duplica.
    /// </summary>
    public static IServiceCollection AddFoundationBusActors(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<CurrentMessage>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IActorSource, BusActorSource>());
        return services;
    }
}
