using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Audit.AspNetCore;

internal enum AuditRefusal
{
    None,

    /// <summary>Veio o id sem o tipo do registro.</summary>
    MissingType,

    /// <summary>A pessoa não pode abrir o registro: o mesmo de um que não existe.</summary>
    NotFound,
}

/// <summary>A regra de leitura de um registro, igual na rota e nas ferramentas.</summary>
internal static class AuditGuard
{
    public static async ValueTask<AuditRefusal> CheckAsync(
        string? entityType, string? entityId, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (entityId is not { Length: > 0 } id)
        {
            return AuditRefusal.None;
        }

        if (entityType is not { Length: > 0 } type)
        {
            return AuditRefusal.MissingType;
        }

        return services.GetService<IAuditAccess>() is { } access && !await access.CanReadAsync(type, id, cancellationToken)
            ? AuditRefusal.NotFound
            : AuditRefusal.None;
    }
}
