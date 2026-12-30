using Microsoft.AspNetCore.Authentication;
using TemplateApp.Api.Authentication;
using TemplateApp.Api.Mcp;
using TemplateApp.Application.Abstractions;
using Foundation.Application;
using Foundation.Application.Behaviors;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;
using Foundation.Mcp;
using Foundation.Realtime.AspNetCore;
using Foundation.RecordSearch.AspNetCore;
using Foundation.ServiceAuth;
using Foundation.Web;

namespace TemplateApp.Api;

internal static class DependencyInjection
{
    public const string OpenApiDocumentName = "v1";

    public static IServiceCollection AddWebApi(this IServiceCollection services, IConfiguration configuration)
    {
        // O gerador de código do Mediator registra todos os handlers da camada de aplicação e os da
        // identidade e do cérebro da plataforma.
        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.Assemblies = [typeof(Application.DependencyInjection), typeof(IdentityDependencyInjection)];
            options.PipelineBehaviors = [typeof(InstrumentationBehavior<,>), typeof(ValidationBehavior<,>)];
        });

        // Erros, segurança, CORS, limites, proxies e JSON: o padrão de API da plataforma.
        services.AddFoundationWeb();

        services.AddScoped<HttpCurrentUser>();
        services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<HttpCurrentUser>());
        services.AddScoped<IUserContext>(provider => provider.GetRequiredService<HttpCurrentUser>());
        services.AddScoped<IClientInfo>(provider => provider.GetRequiredService<HttpCurrentUser>());

        // O cookie de sessão autentica a API; o token do provedor de identidade, só o MCP; o token de máquina de outro app, em nome
        // de uma pessoa, só /api/svc (a rota decide).
        services.AddAuthentication(ServiceAuthDefaults.RouteScheme)
            .AddFoundationIdentityWeb(configuration)
            .AddFoundationMcpAuthentication(configuration)
            .AddFoundationServiceAuthentication(configuration, otherwise: McpAuthenticationDefaults.RouteScheme);
        services.AddAppMcp();
        // A paleta acha também os registros dos outros apps, com o acesso que a pessoa tem em cada um.
        services.AddFoundationRecordSearchAcrossApps(configuration);

        // O stream das telas abertas (SSE): retomada, sinal de vida e limite de abas por pessoa.
        services.AddFoundationStreamEndpoint();

        services.AddFoundationOpenApi(
            "TemplateApp API",
            "API do TemplateApp. Autenticação por cookie de sessão; erros no formato ProblemDetails " +
            "(RFC 9457) com os campos extras `code` e `traceId`.",
            OpenApiDocumentName);

        return services;
    }
}
