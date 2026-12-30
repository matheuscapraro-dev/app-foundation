using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Foundation.Application;

namespace Foundation.Web;

/// <summary>
/// Marca um endpoint que trata da conta da pessoa, não de dados de uma empresa (login, convite,
/// troca de empresa). Nele o escopo não recebe a empresa da sessão: esses casos de uso gravam
/// vínculos em outra empresa (aceitar convite) e escolhem a empresa por conta própria.
/// </summary>
public sealed class TenantAgnosticMetadata
{
    public static readonly TenantAgnosticMetadata Instance = new();

    private TenantAgnosticMetadata()
    {
    }
}

public static class TenantAgnosticExtensions
{
    public static TBuilder TenantAgnostic<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(TenantAgnosticMetadata.Instance);
}

/// <summary>
/// Roda logo após a autenticação: define a empresa do escopo (que ativa o filtro de empresa do
/// banco) e marca logs e traces com empresa e pessoa, para dar para filtrar por cliente.
/// </summary>
public sealed class RequestContextMiddleware(RequestDelegate next, ILogger<RequestContextMiddleware> logger)
{
    /// <summary>Devolvido em toda resposta que passa pelo escopo, para o front mostrar como código de suporte.</summary>
    public const string TraceIdHeader = "X-Trace-Id";

    public async Task InvokeAsync(HttpContext context, IUserContext user, ITenantContext tenantContext)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(tenantContext);

        // O mesmo id do `traceId` dos erros: o do trace, ou o da requisição quando nada está rastreando.
        var activity = Activity.Current;
        context.Response.Headers[TraceIdHeader] = activity?.TraceId.ToString() ?? context.TraceIdentifier;

        // A empresa vem com a pessoa (sessão, /mcp, ServiceAuth) ou sozinha: a chamada de outro app em nome
        // da empresa (rota de sistema do ServiceAuth) tem empresa e nenhuma pessoa.
        if (user.TenantId is not { } tenantId)
        {
            await next(context);
            return;
        }

        if (context.GetEndpoint()?.Metadata.GetMetadata<TenantAgnosticMetadata>() is null)
        {
            tenantContext.Set(tenantId);
        }

        var scope = new Dictionary<string, object> { [TelemetryTags.TenantId] = tenantId };
        activity?.SetTag(TelemetryTags.TenantId, tenantId);
        if (user.UserId is { } userId)
        {
            activity?.SetTag(TelemetryTags.UserId, userId);
            scope[TelemetryTags.UserId] = userId;
        }

        using (logger.BeginScope(scope))
        {
            await next(context);
        }
    }
}
