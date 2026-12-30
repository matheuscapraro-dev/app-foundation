using System.Collections.Frozen;
using System.Reflection;
using Foundation.Domain;

namespace Foundation.Persistence;

/// <summary>
/// Mapa entre o nome estável de cada evento (gravado na outbox) e o tipo .NET, montado a partir dos
/// assemblies do domínio do app. Evento sem <c>[DomainEvent("nome")]</c> ou com nome repetido derruba a
/// aplicação logo na inicialização, não na primeira entrega.
/// </summary>
public sealed class DomainEventRegistry
{
    private readonly FrozenDictionary<string, Type> _typesByName;
    private readonly FrozenDictionary<Type, string> _namesByType;

    public DomainEventRegistry(params IEnumerable<Assembly> assemblies)
        : this(Scan(assemblies))
    {
    }

    private DomainEventRegistry(IEnumerable<Type> types)
    {
        var typesByName = new Dictionary<string, Type>(StringComparer.Ordinal);

        foreach (var type in types)
        {
            if (!typeof(IDomainEvent).IsAssignableFrom(type) || type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            var name = type.GetCustomAttribute<DomainEventAttribute>()?.Name
                ?? throw new InvalidOperationException($"{type.FullName} precisa do atributo [DomainEvent(\"nome\")].");

            if (!typesByName.TryAdd(name, type))
            {
                throw new InvalidOperationException(
                    $"O nome de evento '{name}' é usado por {typesByName[name].FullName} e {type.FullName}.");
            }
        }

        _typesByName = typesByName.ToFrozenDictionary(StringComparer.Ordinal);
        _namesByType = typesByName.ToFrozenDictionary(pair => pair.Value, pair => pair.Key);
    }

    /// <summary>Só os tipos dados, sem varrer assembly (provas).</summary>
    internal static DomainEventRegistry FromTypes(params IEnumerable<Type> types) => new(types);

    /// <summary>Os nomes conhecidos (para conferência na inicialização e em provas).</summary>
    public IReadOnlyCollection<string> Names => _typesByName.Keys;

    public string NameOf(Type eventType) => _namesByType.TryGetValue(eventType, out var name)
        ? name
        : throw new InvalidOperationException($"{eventType.FullName} não é um evento de domínio registrado.");

    public Type? TypeOf(string name) => _typesByName.GetValueOrDefault(name);

    private static IEnumerable<Type> Scan(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        return assemblies.Distinct().SelectMany(assembly => assembly.GetTypes());
    }
}
