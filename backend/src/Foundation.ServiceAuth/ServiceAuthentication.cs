using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;
using Foundation.Web;

namespace Foundation.ServiceAuth;

/// <summary>
/// O lado que recebe. Em <see cref="ServiceAuthDefaults.PathPrefix"/> só entra um access token do Foundation
/// ID de um app conhecido (<see cref="ServiceAuthOptions.Callers"/>), com a pessoa e a organização nos
/// cabeçalhos: a pessoa vira a conta deste app, na empresa daquela organização e com o papel do vínculo,
/// como numa sessão. O app que chamou fica na claim <see cref="ServiceAuthDefaults.CallerClaim"/>.
/// </summary>
public static class ServiceAuthentication
{
    /// <summary>
    /// Registra o esquema e o que escolhe pela rota. <paramref name="otherwise"/> é o esquema das outras
    /// rotas (a sessão, ou o que escolhe entre sessão e <c>/mcp</c>); o app usa
    /// <see cref="ServiceAuthDefaults.RouteScheme"/> como padrão.
    /// </summary>
    public static AuthenticationBuilder AddFoundationServiceAuthentication(
        this AuthenticationBuilder builder,
        IConfiguration configuration,
        string otherwise)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        var provider = (configuration[$"{AuthOptions.SectionName}:{nameof(AuthOptions.CentralProvider)}"] ?? "foundation").ToLowerInvariant();
        var settings = configuration.GetSection($"{IdentityWebDependencyInjection.ProvidersSection}:{provider}").Get<ExternalProviderSettings>()
            ?? new ExternalProviderSettings();
        builder.Services.AddOptions<ServiceAuthOptions>().BindConfiguration(ServiceAuthOptions.SectionName);

        builder.AddPolicyScheme(ServiceAuthDefaults.RouteScheme, displayName: null, options =>
            options.ForwardDefaultSelector = context => context.Request.Path.StartsWithSegments(ServiceAuthDefaults.PathPrefix)
                ? ServiceAuthDefaults.Scheme
                : otherwise);

        builder.AddJwtBearer(ServiceAuthDefaults.Scheme, options =>
        {
            options.Authority = settings.Authority;
            options.RequireHttpsMetadata = settings.RequireHttpsMetadata;
            options.MapInboundClaims = false;
            options.RefreshOnIssuerKeyNotFound = true;
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context => ResolveAsync(context, provider),
                OnChallenge = WriteChallengeAsync,
                OnForbidden = context => context.HttpContext.WriteProblemAsync(
                    StatusCodes.Status403Forbidden, HttpErrorCodes.Forbidden, "Você não tem permissão para fazer isso."),
            };
        });

        builder.Services.AddOptions<JwtBearerOptions>(ServiceAuthDefaults.Scheme)
            .Configure<IOptions<ServiceAuthOptions>>((options, service) =>
            {
                options.TokenValidationParameters.ValidAudiences = service.Value.Audiences;
                options.TokenValidationParameters.ValidateAudience = true;
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            });
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IServiceCaller, HttpServiceCaller>();
        builder.Services.AddScoped<IActorSource, ServiceActorSource>();
        return builder;
    }

    private static async Task ResolveAsync(TokenValidatedContext context, string provider)
    {
        var token = context.Principal!;
        if (token.FindFirst("nonce") is not null)
        {
            context.Fail("O token não é um access token do provedor de identidade.");
            return;
        }

        var client = token.FindFirstValue("client_id") ?? token.FindFirstValue("azp");
        var callers = context.HttpContext.RequestServices.GetRequiredService<IOptions<ServiceAuthOptions>>().Value.Callers;
        if (client is null || !callers.TryGetValue(client, out var caller))
        {
            context.Fail("O token foi emitido a um app que este não conhece.");
            return;
        }

        var request = context.Request;
        var actor = request.Headers[ServiceAuthDefaults.ActorHeader].ToString();
        var organization = request.Headers[ServiceAuthDefaults.OrganizationHeader].ToString();
        var system = request.Path.StartsWithSegments(ServiceAuthDefaults.SystemPathPrefix);
        if (organization.Length == 0 || (!system && actor.Length == 0))
        {
            context.Fail(system
                ? $"A chamada precisa dizer a empresa ({ServiceAuthDefaults.OrganizationHeader})."
                : $"A chamada precisa dizer a pessoa ({ServiceAuthDefaults.ActorHeader}) e a empresa ({ServiceAuthDefaults.OrganizationHeader}).");
            return;
        }

        var services = context.HttpContext.RequestServices;
        var tenantId = await services.GetRequiredService<ITenantOrganizations>().TenantOfAsync(organization, context.HttpContext.RequestAborted);
        if (tenantId is null)
        {
            Refuse(context, ServiceAuthErrors.CompanyNotHere);
            return;
        }

        // Em nome da empresa: a identidade tem só a empresa e o app que chamou (nenhum usuário, nenhum papel).
        if (system)
        {
            context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(IdentityClaims.TenantId, tenantId.Value.ToString()),
                    new Claim(ServiceAuthDefaults.CallerClaim, caller),
                ],
                ServiceAuthDefaults.Scheme,
                IdentityClaims.UserId,
                IdentityClaims.Role));
            return;
        }

        var resolved = await services.GetRequiredService<AccessTokenIdentityResolver>()
            .ResolveAsync(provider, actor, tenantId, context.HttpContext.RequestAborted);
        if (resolved.IsFailure)
        {
            Refuse(context, resolved.Error);
            return;
        }

        var identity = resolved.Value;
        var issuedAt = context.SecurityToken.ValidFrom;
        Claim[] claims =
        [
            new(IdentityClaims.UserId, identity.UserId.ToString()),
            new(IdentityClaims.TenantId, identity.TenantId.ToString()),
            new(IdentityClaims.Role, identity.Role.ToString()),
            new(IdentityClaims.AuthenticatedAt, new DateTimeOffset(issuedAt, TimeSpan.Zero).ToString("O", CultureInfo.InvariantCulture)),
            new(ServiceAuthDefaults.CallerClaim, caller),
        ];
        context.Principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, ServiceAuthDefaults.Scheme, IdentityClaims.UserId, IdentityClaims.Role));
    }

    private static void Refuse(TokenValidatedContext context, Domain.Error error)
    {
        context.HttpContext.Items[typeof(ServiceAuthentication)] = error;
        context.Fail(error.Message);
    }

    /// <summary>Token bom, mas a pessoa ou a empresa não estão aqui: 403 com o código; o resto, 401.</summary>
    private static async Task WriteChallengeAsync(JwtBearerChallengeContext context)
    {
        context.HandleResponse();
        if (context.HttpContext.Items[typeof(ServiceAuthentication)] is Domain.Error error)
        {
            await context.HttpContext.WriteProblemAsync(StatusCodes.Status403Forbidden, error.Code, error.Message);
            return;
        }

        await context.HttpContext.WriteProblemAsync(
            StatusCodes.Status401Unauthorized, AuthErrors.NotAuthenticated.Code, "Envie o token de serviço do provedor de identidade, a pessoa e a empresa.");
    }
}

public static class ServiceAuthErrors
{
    public static readonly Domain.Error CompanyNotHere =
        Domain.Error.Forbidden("service.company_not_here", "Essa empresa não usa este app.");
}

/// <summary>Que app fez a chamada; nulo quando é uma pessoa direto (sessão ou <c>/mcp</c>).</summary>
public interface IServiceCaller
{
    string? App { get; }
}

internal sealed class HttpServiceCaller(IHttpContextAccessor http) : IServiceCaller
{
    public string? App => http.HttpContext?.User.FindFirstValue(ServiceAuthDefaults.CallerClaim);
}

/// <summary>
/// O que outro app muda aqui sai com o nome dele na autoria, e com a pessoa em nome de quem ele chamou
/// (nenhuma, nas rotas em nome da empresa).
/// </summary>
internal sealed class ServiceActorSource(IHttpContextAccessor http) : IActorSource
{
    public ActorStamp? Current
    {
        get
        {
            var user = http.HttpContext?.User;
            if (user?.FindFirstValue(ServiceAuthDefaults.CallerClaim) is not { Length: > 0 } caller)
            {
                return null;
            }

            return new ActorStamp(
                ActorKinds.Integration,
                Guid.TryParse(user.FindFirstValue(IdentityClaims.UserId), out var userId) ? userId : null,
                Origin: caller);
        }
    }
}
