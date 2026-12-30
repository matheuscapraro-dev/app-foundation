using System.Diagnostics;
using System.Net;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Foundation.Web;

/// <summary>Marcas das verificações de saúde que as rotas de <see cref="WebDependencyInjection.MapFoundationHealthChecks"/> leem.</summary>
public static class HealthCheckTags
{
    /// <summary>O que impede a instância de atender (o banco): entra em <c>/health/ready</c>.</summary>
    public const string Readiness = "ready";

    /// <summary>Serviços de fora, para diagnóstico: entram em <c>/health/dependencies</c>, nunca derrubam a instância.</summary>
    public const string Dependencies = "dependencies";
}

public static class WebDependencyInjection
{
    /// <summary>
    /// O padrão de API da Foundation: erros em ProblemDetails com <c>code</c> e <c>traceId</c>, exceções
    /// tratadas, limites de requisição, CORS e CSRF pela mesma lista de origens, proxies confiáveis,
    /// JSON estrito e tudo exigindo login (o endpoint diz <c>AllowAnonymous</c> quando não exige).
    /// O app registra a autenticação, o <see cref="Application.IUserContext"/> e o <see cref="IPermissionEvaluator"/>.
    /// </summary>
    public static IServiceCollection AddFoundationWeb(this IServiceCollection services)
    {
        services.AddOptions<SecurityOptions>()
            .BindConfiguration(SecurityOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RateLimitOptions>()
            .BindConfiguration(RateLimitOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<DatabaseQueriesOptions>()
            .BindConfiguration(DatabaseQueriesOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpContextAccessor();

        // Esquecer a autorização num endpoint novo resulta em 401, nunca em dado exposto.
        services.AddAuthorization(options =>
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

        // Sem avaliador do app, nenhuma permissão é concedida (falha fechada).
        services.TryAddSingleton<IPermissionEvaluator, DenyAllPermissions>();

        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Instance ??= $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}";

            // Erros gerados pelo próprio framework (rota inexistente, corpo ilegível...) também
            // saem com `code` e mensagem em português, como os do app.
            if (!context.ProblemDetails.Extensions.ContainsKey(ProblemFields.Code))
            {
                var (code, detail) = HttpErrorCodes.ForStatus(context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode);
                context.ProblemDetails.Extensions[ProblemFields.Code] = code;
                context.ProblemDetails.Detail ??= detail;
            }

            context.ProblemDetails.Extensions[ProblemFields.TraceId] =
                Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier;
        });
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddPlatformRateLimiting();

        // O front pode morar em outra origem (ex.: app.dominio chamando api.dominio). Só as origens
        // de Security:AllowedOrigins podem ler respostas e enviar o cookie de sessão; é a mesma
        // lista que a proteção contra CSRF usa para aceitar escritas.
        services.AddCors();
        services.AddOptions<CorsOptions>().Configure<IOptions<SecurityOptions>>((cors, security) =>
            cors.AddDefaultPolicy(policy => policy
                .WithOrigins([.. security.Value.AllowedOrigins.Select(origin => origin.TrimEnd('/'))])
                .AllowCredentials()
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                .WithHeaders("Content-Type", "Last-Event-ID")
                .WithExposedHeaders("Retry-After", RequestContextMiddleware.TraceIdHeader)
                .SetPreflightMaxAge(TimeSpan.FromHours(1))));

        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());

            // Número é número: não aceitar "25" como 25 mantém o contrato (e os tipos do front) exatos.
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });

        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<SecurityOptions>>((forwarded, security) =>
        {
            forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            forwarded.ForwardLimit = security.Value.ForwardLimit;

            foreach (var proxy in security.Value.TrustedProxies)
            {
                forwarded.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            foreach (var network in security.Value.TrustedNetworks)
            {
                forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

        return services;
    }

    /// <summary>
    /// O contrato OpenAPI no padrão da Foundation, de onde o front gera os tipos: <c>CreateContact.Command</c>
    /// vira <c>CreateContactCommand</c>, e <c>long</c> sai como número comum (cabe com folga em 2^53).
    /// </summary>
    public static IServiceCollection AddFoundationOpenApi(
        this IServiceCollection services,
        string title,
        string description,
        string documentName = "v1",
        Action<OpenApiOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        services.AddOpenApi(documentName, options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = title;
                document.Info.Version = documentName;
                document.Info.Description = description;
                return Task.CompletedTask;
            });

            options.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonTypeInfo.Type == typeof(long) || context.JsonTypeInfo.Type == typeof(long?))
                {
                    schema.Format = null;
                }

                return Task.CompletedTask;
            });

            options.CreateSchemaReferenceId = typeInfo =>
                typeInfo.Type is { IsNested: true, IsGenericType: false, DeclaringType: { } declaringType }
                    ? $"{declaringType.Name}{typeInfo.Type.Name}"
                    : OpenApiOptions.CreateDefaultSchemaReferenceId(typeInfo);

            configure?.Invoke(options);
        });

        return services;
    }

    /// <summary>
    /// O pipeline na ordem que é parte do desenho de segurança: proxies, contagem de consultas ao banco,
    /// exceções, cabeçalhos, CORS, HSTS (fora de desenvolvimento), autenticação, escopo da requisição, CSRF,
    /// limites e autorização.
    /// Os endpoints vêm depois.
    /// </summary>
    public static WebApplication UseFoundationWeb(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseForwardedHeaders();
        app.UseMiddleware<DatabaseQueriesMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseCors();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseAuthentication();
        app.UseMiddleware<RequestContextMiddleware>();
        app.UseMiddleware<CsrfProtectionMiddleware>();
        app.UseRateLimiter();
        app.UseAuthorization();
        return app;
    }

    /// <summary>
    /// <c>/health/live</c> (o processo responde), <c>/health/ready</c> (as verificações marcadas com
    /// <see cref="HealthCheckTags.Readiness"/>) e <c>/health/dependencies</c> (as marcadas com
    /// <see cref="HealthCheckTags.Dependencies"/>), abertas e fora dos limites de requisição.
    /// </summary>
    public static IEndpointRouteBuilder MapFoundationHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
            .AllowAnonymous()
            .DisableRateLimiting();
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(HealthCheckTags.Readiness),
        })
            .AllowAnonymous()
            .DisableRateLimiting();
        endpoints.MapHealthChecks("/health/dependencies", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(HealthCheckTags.Dependencies),
        })
            .AllowAnonymous()
            .DisableRateLimiting();
        return endpoints;
    }

    private sealed class DenyAllPermissions : IPermissionEvaluator
    {
        public bool HasPermission(System.Security.Claims.ClaimsPrincipal user, string permission) => false;
    }
}
