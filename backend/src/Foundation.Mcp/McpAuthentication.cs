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

namespace Foundation.Mcp;

public static class McpAuthenticationDefaults
{
    /// <summary>Token do provedor de identidade no cabeçalho Authorization. Só vale em <c>/mcp</c>.</summary>
    public const string Scheme = "FoundationToken";

    /// <summary>Escolhe o esquema pela rota: <c>/mcp</c> só por token, o resto só pelo cookie de sessão.</summary>
    public const string RouteScheme = "ByRoute";

    public const string TenantHeader = "Foundation-Tenant";

    /// <summary>
    /// O cliente do provedor de identidade que recebeu o token: quem age em nome da pessoa (o Assistente, num token
    /// trocado). A troca simples do Zitadel não põe <c>act</c>; o cliente é que identifica o Assistente.
    /// </summary>
    public const string ClientClaim = "client_id";
}

/// <summary>
/// A autenticação do MCP. O token é um JWT do provedor de identidade validado aqui mesmo (emissor, audiência,
/// assinatura e validade; só as chaves públicas são buscadas, e ficam em cache). O <c>sub</c> vira
/// a conta do app, a empresa vem do cabeçalho <c>Foundation-Tenant</c> e o papel vem do vínculo, como
/// numa sessão. Cookie não autentica o MCP: uma página aberta no navegador não age pela pessoa.
/// </summary>
public static class McpAuthentication
{
    /// <summary>
    /// O esquema do token (<see cref="McpAuthenticationDefaults.Scheme"/>) e o que escolhe pela rota
    /// (<see cref="McpAuthenticationDefaults.RouteScheme"/>), para o app usar como padrão:
    /// <c>AddAuthentication(McpAuthenticationDefaults.RouteScheme)</c>. Encadeie depois de
    /// <c>AddFoundationIdentityWeb</c>.
    /// </summary>
    public static AuthenticationBuilder AddFoundationMcpAuthentication(this AuthenticationBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        var provider = (configuration[$"{AuthOptions.SectionName}:{nameof(AuthOptions.CentralProvider)}"] ?? "foundation").ToLowerInvariant();
        var settings = configuration.GetSection($"{IdentityWebDependencyInjection.ProvidersSection}:{provider}").Get<ExternalProviderSettings>()
            ?? new ExternalProviderSettings();

        builder.AddPolicyScheme(McpAuthenticationDefaults.RouteScheme, displayName: null, options =>
            options.ForwardDefaultSelector = context => context.Request.Path.StartsWithSegments(McpServer.Path)
                ? McpAuthenticationDefaults.Scheme
                : SessionAuthenticationDefaults.Scheme);

        builder.AddJwtBearer(McpAuthenticationDefaults.Scheme, options =>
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

        // A audiência é a do app no provedor de identidade (Mcp:Audiences); sem nenhuma, nenhum token passa.
        builder.Services.AddOptions<JwtBearerOptions>(McpAuthenticationDefaults.Scheme)
            .Configure<IOptions<McpOptions>>((options, mcp) =>
            {
                options.TokenValidationParameters.ValidAudiences = mcp.Value.Audiences;
                options.TokenValidationParameters.ValidateAudience = true;
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            });
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IActorSource, McpActorSource>();
        return builder;
    }

    private static async Task ResolveAsync(TokenValidatedContext context, string provider)
    {
        var token = context.Principal!;
        // id_token não é credencial de acesso: ele carrega nonce, o access token não.
        if (token.FindFirst("nonce") is not null || token.FindFirstValue("sub") is not { Length: > 0 } subject)
        {
            context.Fail("O token não é um access token do provedor de identidade.");
            return;
        }

        var client = token.FindFirstValue(McpAuthenticationDefaults.ClientClaim) ?? token.FindFirstValue("azp");
        var services = context.HttpContext.RequestServices;
        var allowed = services.GetRequiredService<IOptions<McpOptions>>().Value.AllowedClients;
        if (allowed.Length > 0
            && (client is null || (!allowed.Contains(client, StringComparer.Ordinal)
                && !services.GetServices<McpTrustedClient>().Any(trusted => string.Equals(trusted.ClientId, client, StringComparison.Ordinal)))))
        {
            context.Fail("O token foi emitido a um cliente que o /mcp não aceita.");
            return;
        }

        Guid? tenantId = null;
        var header = context.Request.Headers[McpAuthenticationDefaults.TenantHeader].ToString();
        if (header.Length > 0)
        {
            if (!Guid.TryParse(header, out var parsed))
            {
                context.Fail($"O cabeçalho {McpAuthenticationDefaults.TenantHeader} precisa ser o id da empresa.");
                return;
            }

            tenantId = parsed;
        }

        var resolver = context.HttpContext.RequestServices.GetRequiredService<AccessTokenIdentityResolver>();
        var resolved = await resolver.ResolveAsync(provider, subject, tenantId, context.HttpContext.RequestAborted);
        if (resolved.IsFailure)
        {
            context.HttpContext.Items[typeof(McpAuthentication)] = resolved.Error;
            context.Fail(resolved.Error.Message);
            return;
        }

        var identity = resolved.Value;
        var issuedAt = context.SecurityToken.ValidFrom;
        var claims = new List<Claim>
        {
            new(IdentityClaims.UserId, identity.UserId.ToString()),
            new(IdentityClaims.TenantId, identity.TenantId.ToString()),
            new(IdentityClaims.Role, identity.Role.ToString()),
            new(IdentityClaims.AuthenticatedAt, new DateTimeOffset(issuedAt, TimeSpan.Zero).ToString("O", CultureInfo.InvariantCulture)),
        };
        if (client is { Length: > 0 })
        {
            claims.Add(new Claim(McpAuthenticationDefaults.ClientClaim, client));
        }

        context.Principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, McpAuthenticationDefaults.Scheme, IdentityClaims.UserId, IdentityClaims.Role));
    }

    /// <summary>
    /// 401 com <c>WWW-Authenticate</c> apontando para os metadados do recurso (RFC 9728), que dizem ao
    /// cliente MCP onde pedir o token. Quando o token é bom mas a pessoa não tem acesso aqui, o
    /// motivo vem no corpo, com o código de sempre.
    /// </summary>
    private static async Task WriteChallengeAsync(JwtBearerChallengeContext context)
    {
        context.HandleResponse();
        var request = context.Request;
        var metadata = $"{request.Scheme}://{request.Host}{McpServer.ResourceMetadataPath}";
        context.Response.Headers.WWWAuthenticate = $"Bearer resource_metadata=\"{metadata}\"";

        if (context.HttpContext.Items[typeof(McpAuthentication)] is Domain.Error error)
        {
            await context.HttpContext.WriteProblemAsync(StatusCodes.Status403Forbidden, error.Code, error.Message);
            return;
        }

        await context.HttpContext.WriteProblemAsync(
            StatusCodes.Status401Unauthorized, AuthErrors.NotAuthenticated.Code, "Envie um token válido do provedor de identidade.");
    }
}

/// <summary>
/// Quem entra pelo <c>/mcp</c> é um agente agindo a pedido da pessoa do token: a autoria do que ele
/// muda diz os dois. O cliente aceito leva o nome do agente (<see cref="McpOptions.AgentName"/>); um
/// cliente qualquer (quem desenvolve, com a lista vazia) aparece pelo próprio id.
/// </summary>
internal sealed class McpActorSource(
    IHttpContextAccessor http,
    IOptions<McpOptions> options,
    IEnumerable<McpTrustedClient> trusted) : IActorSource
{
    public ActorStamp? Current
    {
        get
        {
            var user = http.HttpContext?.User;
            if (user?.Identity is not { IsAuthenticated: true, AuthenticationType: McpAuthenticationDefaults.Scheme })
            {
                return null;
            }

            var client = user.FindFirstValue(McpAuthenticationDefaults.ClientClaim);
            var known = client is not null
                && (options.Value.AllowedClients.Contains(client, StringComparer.Ordinal)
                    || trusted.Any(item => string.Equals(item.ClientId, client, StringComparison.Ordinal)));
            return new ActorStamp(
                ActorKinds.Agent,
                Guid.TryParse(user.FindFirstValue(IdentityClaims.UserId), out var userId) ? userId : null,
                Origin: known ? options.Value.AgentName : client ?? "MCP");
        }
    }
}
