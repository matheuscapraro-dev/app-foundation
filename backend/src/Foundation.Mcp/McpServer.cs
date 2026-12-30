using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;

namespace Foundation.Mcp;

public sealed class McpOptions
{
    public const string SectionName = "Mcp";

    /// <summary>Liga o <c>/mcp</c>. Desligado, a rota nem existe.</summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// As audiências aceitas nos tokens do provedor de identidade: a do app (id do projeto ou do recurso), a
    /// mesma que o Assistente pede na troca de token. Sem nenhuma, nenhum token passa.
    /// </summary>
    public string[] Audiences { get; init; } = [];

    /// <summary>
    /// Os clientes do provedor de identidade cujos tokens o <c>/mcp</c> aceita (<c>client_id</c>, ou <c>azp</c>). No
    /// Zitadel todo app do projeto recebe a audiência dos outros, então só a audiência não basta: sem
    /// esta lista, o token que uma pessoa usa em outro app abriria este em nome dela. Vazia, aceita
    /// qualquer cliente (para quem desenvolve, com token próprio).
    /// </summary>
    public string[] AllowedClients { get; init; } = [];

    /// <summary>
    /// O nome do agente que entra pelo <c>/mcp</c> com um cliente aceito, como fica na autoria do que
    /// ele muda ("Assistente, a pedido de Fulano").
    /// </summary>
    public string AgentName { get; init; } = "Assistente";

    /// <summary>Quantos itens uma ferramenta devolve no máximo: cada item custa tokens a quem chamou.</summary>
    [Range(1, 50)]
    public int MaxItems { get; init; } = 25;
}

/// <summary>
/// Um cliente que o próprio app traz e que o <c>/mcp</c> aceita além de <see cref="McpOptions.AllowedClients"/>
/// (o agente do app, com token assinado por ele): quem registra garante a conferência do resto do token.
/// </summary>
public sealed record McpTrustedClient(string ClientId);

/// <summary>
/// O app como servidor MCP: as mesmas consultas da API, para agentes e para o Assistente. Sem estado (cada
/// chamada é independente, qualquer instância atende) e no mesmo processo da API. Chamada com
/// <c>Idempotency-Key</c> roda uma vez só (ver <see cref="McpIdempotency"/>).
/// </summary>
public static class McpServer
{
    public const string Path = "/mcp";
    public const string ResourceMetadataPath = "/.well-known/oauth-protected-resource/mcp";

    /// <summary>
    /// As opções do SDK (que já sabem serializar os tipos do protocolo), sem nulos e com enum por
    /// nome: passe às ferramentas do app (<c>WithTools&lt;T&gt;(McpServer.JsonOptions)</c>).
    /// </summary>
    public static JsonSerializerOptions JsonOptions { get; } = new(McpJsonUtilities.DefaultOptions)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// As opções (<c>Mcp</c>) e o servidor MCP sem estado, com o nome e as instruções do app. As
    /// ferramentas entram no retorno: <c>.WithTools&lt;MinhasFerramentas&gt;(McpServer.JsonOptions)</c>.
    /// </summary>
    public static IMcpServerBuilder AddFoundationMcp(this IServiceCollection services, string name, string title, string instructions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        services.AddOptions<McpOptions>()
            .BindConfiguration(McpOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // A chave de idempotência (McpIdempotency) usa o cache do app, se ele registrou um; senão, o da memória.
        services.AddHttpContextAccessor();
        services.AddDistributedMemoryCache();

        // O esquema da saída de cada ferramenta não exige os campos vazios que JsonOptions tira da resposta.
        services.AddSingleton<IPostConfigureOptions<ModelContextProtocol.Server.McpServerOptions>, McpOutputSchemas>();

        return services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = name, Title = title, Version = "1" };
                options.ServerInstructions = instructions;
            })
            .WithHttpTransport(options => options.Stateless = true)
            .WithRequestFilters(filters => filters.AddCallToolFilter(McpIdempotency.Filter));
    }

    /// <summary>
    /// <c>/mcp</c> (só por token, ver <see cref="McpAuthentication"/>) e os metadados do recurso
    /// (RFC 9728), quando <see cref="McpOptions.Enabled"/>.
    /// </summary>
    public static IEndpointRouteBuilder MapFoundationMcp(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        if (!endpoints.ServiceProvider.GetRequiredService<IOptions<McpOptions>>().Value.Enabled)
        {
            return endpoints;
        }

        endpoints.MapMcp(Path)
            .RequireAuthorization(policy => policy
                .AddAuthenticationSchemes(McpAuthenticationDefaults.Scheme)
                .RequireAuthenticatedUser())
            .ExcludeFromDescription();

        // Onde um cliente MCP descobre quem emite o token (RFC 9728).
        endpoints.MapGet(ResourceMetadataPath, (HttpRequest request, IConfiguration configuration) =>
            {
                var provider = (configuration[$"{AuthOptions.SectionName}:{nameof(AuthOptions.CentralProvider)}"] ?? "foundation").ToLowerInvariant();
                var authority = configuration[$"{IdentityWebDependencyInjection.ProvidersSection}:{provider}:Authority"];
                return Results.Json(new ProtectedResourceMetadata(
                    $"{request.Scheme}://{request.Host}{Path}",
                    authority is null ? [] : [authority.TrimEnd('/')],
                    ["header"]));
            })
            .AllowAnonymous()
            .ExcludeFromDescription();
        return endpoints;
    }

    private sealed record ProtectedResourceMetadata(
        [property: JsonPropertyName("resource")] string Resource,
        [property: JsonPropertyName("authorization_servers")] string[] AuthorizationServers,
        [property: JsonPropertyName("bearer_methods_supported")] string[] BearerMethodsSupported);
}
