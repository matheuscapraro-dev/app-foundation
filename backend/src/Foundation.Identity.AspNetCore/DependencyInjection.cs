using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Foundation.Application;
using Foundation.Web;

namespace Foundation.Identity.AspNetCore;

public static class IdentityWebDependencyInjection
{
    public const string ProvidersSection = "Auth:Providers";

    /// <summary>
    /// O cookie de sessão (<see cref="SessionAuthenticationDefaults.Scheme"/>), o login pelo
    /// provedor de identidade (<c>Auth:Providers:{Auth:CentralProvider}</c>, OIDC com PKCE), a saída coordenada,
    /// o aviso de conta desativada, quem está logado (<see cref="HttpSessionUser"/>) e as permissões
    /// pelo papel. Chame depois de <c>AddFoundationIdentity</c>. O esquema padrão é do app
    /// (<c>AddAuthentication(SessionAuthenticationDefaults.Scheme)</c>, ou um que escolha por rota).
    /// </summary>
    /// <exception cref="InvalidOperationException">Sem Authority, ClientId e ClientSecret: ninguém entraria.</exception>
    public static AuthenticationBuilder AddFoundationIdentityWeb(
        this AuthenticationBuilder builder,
        IConfiguration configuration,
        Action<IdentityWebOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        var services = builder.Services;

        var web = services.AddOptions<IdentityWebOptions>()
            .Configure(options =>
            {
                if (configuration[IdentityWebOptions.FrontendBaseUrlKey] is { Length: > 0 } frontend)
                {
                    options.FrontendBaseUrl = frontend;
                }
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();
        if (configure is not null)
        {
            web.Configure(configure);
        }

        services.AddHttpContextAccessor();
        services.TryAddScoped<HttpSessionUser>();
        services.TryAddScoped<ISessionUser>(provider => provider.GetRequiredService<HttpSessionUser>());
        services.TryAddScoped<IUserContext>(provider => provider.GetRequiredService<ISessionUser>());
        services.TryAddScoped<ICurrentActor>(provider => provider.GetRequiredService<ISessionUser>());
        services.TryAddScoped<IClientInfo>(provider => provider.GetRequiredService<HttpSessionUser>());
        // Substitui o padrão da camada web (que nega tudo): as permissões vêm do papel da sessão.
        services.Replace(ServiceDescriptor.Singleton<IPermissionEvaluator, RolePermissionEvaluator>());

        services.TryAddSingleton<FrontLinks>();
        services.TryAddSingleton<ExternalSignupTicket>();
        services.TryAddScoped<ExternalLogout>();
        services.TryAddScoped<AccountEvents>();

        builder.AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationDefaults.Scheme, null);
        return builder.AddCentralProvider(configuration);
    }

    private static AuthenticationBuilder AddCentralProvider(this AuthenticationBuilder builder, IConfiguration configuration)
    {
        var key = (configuration[$"{AuthOptions.SectionName}:{nameof(AuthOptions.CentralProvider)}"] ?? "foundation").ToLowerInvariant();
        var settings = configuration.GetSection($"{ProvidersSection}:{key}").Get<ExternalProviderSettings>() ?? new ExternalProviderSettings();
        if (string.IsNullOrWhiteSpace(settings.Authority) || string.IsNullOrWhiteSpace(settings.ClientId) || string.IsNullOrWhiteSpace(settings.ClientSecret))
        {
            throw new InvalidOperationException(
                $"{ProvidersSection}:{key} precisa de Authority, ClientId e ClientSecret (o provedor de identidade): sem ele ninguém entra. " +
                "Em desenvolvimento, use o cliente de desenvolvimento do app no provedor de identidade de acc.");
        }

        if (settings.TrustEmail && AcceptsAnyDirectory(settings.Authority))
        {
            throw new InvalidOperationException(
                $"{ProvidersSection}:{key} usa TrustEmail com um endereço que aceita qualquer diretório da Microsoft: o administrador de outro " +
                "diretório entraria com o e-mail de outra pessoa. Troque common, organizations ou consumers pelo id do seu diretório.");
        }

        var provider = new ExternalProvider(
            key,
            settings.DisplayName ?? "provedor de identidade",
            principal => ReadIdentity(key, settings, principal),
            settings.AccountUrl,
            settings.EndSessionHint,
            HomeUrl: settings.Authority!.TrimEnd('/') + "/",
            EventSigningKey: settings.EventSigningKey);

        builder.AddOpenIdConnect(key, provider.DisplayName, options => Configure(options, settings));
        builder.Services.AddOptions<OpenIdConnectOptions>(key)
            .Configure<IOptions<IdentityWebOptions>>((options, web) => options.CallbackPath = web.Value.CallbackPath(key));
        builder.Services.AddSingleton(new ExternalProviderRegistry(provider));
        return builder;
    }

    private static void Configure(OpenIdConnectOptions options, ExternalProviderSettings settings)
    {
        options.Authority = settings.Authority;
        options.RequireHttpsMetadata = settings.RequireHttpsMetadata;
        options.ClientId = settings.ClientId;
        options.ClientSecret = settings.ClientSecret;

        // Authorization code + PKCE, com o código trocado aqui no servidor (com o client secret).
        // A volta do provedor é um GET (query), e não um POST de outro site, que a proteção contra
        // CSRF recusaria.
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("email");
        options.Scope.Add("profile");
        if (settings.OrganizationScope is { Length: > 0 } organizationScope)
        {
            options.Scope.Add(organizationScope);
        }

        // Só a identidade interessa: nenhum token do provedor é guardado nem usado depois.
        options.SaveTokens = false;
        options.GetClaimsFromUserInfoEndpoint = false;
        options.MapInboundClaims = false;
        options.DisableTelemetry = true;

        // A volta é navegação de topo (GET), então Lax basta; None exigiria HTTPS em desenvolvimento.
        options.CorrelationCookie.SameSite = SameSiteMode.Lax;
        options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.NonceCookie.SameSite = SameSiteMode.Lax;
        options.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        options.Events = new OpenIdConnectEvents
        {
            // Sem prompt, para a sessão do provedor de identidade valer sem clique; "create" quando a pessoa veio
            // criar conta, "select_account" quando pediu para escolher a conta.
            OnRedirectToIdentityProvider = context =>
            {
                var items = context.Properties.Items;
                if (items.TryGetValue(ExternalLoginItems.Prompt, out var prompt) && prompt is not null)
                {
                    context.ProtocolMessage.Prompt = prompt;
                }

                if (items.TryGetValue(ExternalLoginItems.LoginHint, out var loginHint) && loginHint is not null)
                {
                    context.ProtocolMessage.LoginHint = loginHint;
                }

                return Task.CompletedTask;
            },
            // O id_token já validado vai para a sessão do app, como dica para a saída coordenada.
            OnTokenValidated = context =>
            {
                if (context.TokenEndpointResponse?.IdToken is { Length: > 0 } idToken)
                {
                    context.Properties!.Items[ExternalLoginItems.IdToken] = idToken;
                }

                return Task.CompletedTask;
            },
            OnTicketReceived = ExternalLoginCallback.OnTicketReceivedAsync,
            OnRemoteFailure = ExternalLoginCallback.OnRemoteFailureAsync,
        };
    }

    /// <summary><c>sub</c>, <c>email</c> e <c>email_verified</c>, como o OIDC define, e a organização da pessoa.</summary>
    private static ExternalIdentityInfo? ReadIdentity(string provider, ExternalProviderSettings settings, ClaimsPrincipal principal)
    {
        var subject = principal.FindFirstValue("sub");
        if (string.IsNullOrEmpty(subject))
        {
            return null;
        }

        return new ExternalIdentityInfo(
            provider,
            subject,
            principal.FindFirstValue("email"),
            IsEmailVerified(settings, principal.FindFirstValue("email_verified")),
            principal.FindFirstValue("name"))
        {
            OrganizationId = principal.FindFirstValue(settings.OrganizationClaim) is { Length: > 0 } organization ? organization : null,
        };
    }

    /// <summary>Os endereços do Microsoft Entra ID que não prendem o login a um diretório.</summary>
    internal static bool AcceptsAnyDirectory(string authority) =>
        Uri.TryCreate(authority, UriKind.Absolute, out var uri)
        && uri.Segments.Select(segment => segment.Trim('/')).Any(segment =>
            segment.Equals("common", StringComparison.OrdinalIgnoreCase)
            || segment.Equals("organizations", StringComparison.OrdinalIgnoreCase)
            || segment.Equals("consumers", StringComparison.OrdinalIgnoreCase));

    /// <summary>O que o provedor diz vale sempre; o silêncio dele só vale com <see cref="ExternalProviderSettings.TrustEmail"/>.</summary>
    internal static bool IsEmailVerified(ExternalProviderSettings settings, string? claim) =>
        claim is null ? settings.TrustEmail : IsTrue(claim);

    private static bool IsTrue(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";
}
