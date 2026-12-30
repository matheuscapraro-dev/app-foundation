using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Contracts.Refs;

namespace Foundation.References;

public static class ReferencesDependencyInjection
{
    /// <summary>
    /// Liga as referências: opções em <c>References</c> e o <see cref="ReferenceOutboxInterceptor"/>, que o
    /// app põe no <c>DbContext</c> depois do carimbo de empresa. O contexto precisa das tabelas da
    /// mensageria (<c>AddMessagingTables</c>) e o app, de <c>AddFoundationMessaging</c> e de um
    /// <c>ITenantOrganizations</c> (vem com a identidade da plataforma).
    /// </summary>
    public static ReferencesBuilder AddFoundationReferences(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<ReferencesOptions>().BindConfiguration(ReferencesOptions.SectionName);
        services.TryAddScoped<ReferenceRegistry>();
        services.TryAddScoped<ReferenceOutboxInterceptor>();
        return new ReferencesBuilder(services);
    }
}

public sealed class ReferencesBuilder(IServiceCollection services)
{
    public IServiceCollection Services { get; } = services;

    /// <summary>Um tipo de registro que outros apps podem citar.</summary>
    public ReferencesBuilder Describe<TDescriptor>()
        where TDescriptor : class, IReferenceDescriptor
    {
        Services.AddScoped<IReferenceDescriptor, TDescriptor>();
        return this;
    }
}

/// <summary>Os descritores do app, pela entidade (a classe exata ou uma base dela, para proxies).</summary>
public sealed class ReferenceRegistry
{
    private readonly Dictionary<Type, IReferenceDescriptor> _byEntity;

    public ReferenceRegistry(IEnumerable<IReferenceDescriptor> descriptors)
    {
        _byEntity = [];
        foreach (var descriptor in descriptors)
        {
            // O tipo vai na referência: o formato é conferido já no registro, não na primeira gravação.
            _ = EntityRef.Create("app", descriptor.Type, "id");
            if (!_byEntity.TryAdd(descriptor.EntityType, descriptor))
            {
                throw new InvalidOperationException($"Dois descritores para {descriptor.EntityType.Name}.");
            }
        }

        if (_byEntity.Values.GroupBy(descriptor => descriptor.Type, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw new InvalidOperationException($"O tipo '{repeated.Key}' está em mais de um descritor.");
        }
    }

    public IReadOnlyCollection<IReferenceDescriptor> All => _byEntity.Values;

    public IReferenceDescriptor? Find(Type entityType)
    {
        for (var type = entityType; type is not null && type != typeof(object); type = type.BaseType)
        {
            if (_byEntity.TryGetValue(type, out var descriptor))
            {
                return descriptor;
            }
        }

        return null;
    }

    /// <summary>O descritor pelo tipo da referência (<c>deal</c>).</summary>
    public IReferenceDescriptor? FindByType(string type) =>
        _byEntity.Values.FirstOrDefault(descriptor => string.Equals(descriptor.Type, type, StringComparison.Ordinal));
}
