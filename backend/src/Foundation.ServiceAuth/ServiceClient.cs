using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;

namespace Foundation.ServiceAuth;

/// <summary>O token de máquina deste app no provedor de identidade (client_credentials), reaproveitado até perto de vencer.</summary>
public interface IServiceTokenSource
{
    ValueTask<string> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Quem está agindo agora, como o outro app reconhece: o <c>sub</c> no provedor de identidade e a organização.</summary>
public sealed record ServiceActor(string Subject, string Organization);

public static class ServiceClientDependencyInjection
{
    /// <summary>O nome do <see cref="HttpClient"/> de um app chamado: <c>foundation-service:tasks</c>.</summary>
    public static string ClientName(string service) => $"foundation-service:{service}";

    /// <summary>
    /// Deixa este app chamar <paramref name="service"/> em nome de quem está logado:
    /// <c>IHttpClientFactory.CreateClient(ServiceClientDependencyInjection.ClientName("tasks"))</c> já sai com o
    /// endereço, o token de máquina e a pessoa e a empresa nos cabeçalhos. A falha de passagem em que repetir é
    /// seguro é tentada de novo dentro do mesmo prazo (ver <see cref="ServiceRetry"/>). Pedir o mesmo app duas vezes
    /// não faz mal.
    /// </summary>
    public static IServiceCollection AddFoundationServiceClient(this IServiceCollection services, IConfiguration configuration, string service)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(service);
        if (!FirstTime(services, ClientName(service)))
        {
            return services;
        }

        services.AddOptions<ServiceAuthOptions>().BindConfiguration(ServiceAuthOptions.SectionName);
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.TryAddSingleton<IServiceTokenSource>(provider => new ClientCredentialsTokenSource(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IOptions<ServiceAuthOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderAuthority(configuration)));
        services.TryAddTransient<ServiceActorHandler>();
        services.AddHttpClient(ClientName(service), (provider, client) =>
            {
                var endpoint = provider.GetRequiredService<IOptions<ServiceAuthOptions>>().Value.Services.GetValueOrDefault(service)
                    ?? throw new InvalidOperationException($"ServiceAuth:Services:{service}:BaseUrl não configurado.");
                client.BaseAddress = new Uri(endpoint.BaseUrl.TrimEnd('/') + "/");
                client.Timeout = endpoint.Timeout;
            })
            .AddHttpMessageHandler<ServiceActorHandler>()
            .AddFoundationServiceRetry();
        return services;
    }

    /// <summary>O nome do <see cref="HttpClient"/> que chama <paramref name="service"/> em nome da empresa: <c>foundation-system:worker</c>.</summary>
    public static string SystemClientName(string service) => $"foundation-system:{service}";

    /// <summary>
    /// Deixa este app chamar <paramref name="service"/> em nome de uma empresa, sem pessoa (no worker, por
    /// exemplo), nas rotas de <see cref="ServiceAuthDefaults.SystemPathPrefix"/>: o cliente
    /// <see cref="SystemClientName"/> sai com o endereço e o token de máquina; quem chama põe a organização
    /// (<see cref="ServiceAuthDefaults.OrganizationHeader"/>) em cada pedido.
    /// </summary>
    public static IServiceCollection AddFoundationSystemServiceClient(this IServiceCollection services, IConfiguration configuration, string service)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(service);
        if (!FirstTime(services, SystemClientName(service)))
        {
            return services;
        }

        services.AddOptions<ServiceAuthOptions>().BindConfiguration(ServiceAuthOptions.SectionName);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IServiceTokenSource>(provider => new ClientCredentialsTokenSource(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IOptions<ServiceAuthOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            ProviderAuthority(configuration)));
        services.TryAddTransient<ServiceTokenHandler>();
        services.AddHttpClient(SystemClientName(service), (provider, client) =>
            {
                var endpoint = provider.GetRequiredService<IOptions<ServiceAuthOptions>>().Value.Services.GetValueOrDefault(service)
                    ?? throw new InvalidOperationException($"ServiceAuth:Services:{service}:BaseUrl não configurado.");
                client.BaseAddress = new Uri(endpoint.BaseUrl.TrimEnd('/') + "/");
                client.Timeout = endpoint.Timeout;
            })
            .AddHttpMessageHandler<ServiceTokenHandler>()
            .AddFoundationServiceRetry();
        return services;
    }

    /// <summary>
    /// Registrar o mesmo cliente de novo empilharia as novas tentativas (3 viram 9): só a primeira vez monta o cliente.
    /// </summary>
    private static bool FirstTime(IServiceCollection services, string client)
    {
        if (services.Any(descriptor => descriptor.ImplementationInstance is RegisteredClient registered && registered.Name == client))
        {
            return false;
        }

        services.AddSingleton(new RegisteredClient(client));
        return true;
    }

    private sealed record RegisteredClient(string Name);

    private static string ProviderAuthority(IConfiguration configuration)
    {
        var provider = (configuration[$"{AuthOptions.SectionName}:{nameof(AuthOptions.CentralProvider)}"] ?? "foundation").ToLowerInvariant();
        return configuration[$"{IdentityWebDependencyInjection.ProvidersSection}:{provider}:{nameof(ExternalProviderSettings.Authority)}"] ?? string.Empty;
    }
}

/// <summary>
/// Põe em cada chamada o token de máquina e quem está agindo (a pessoa logada nesta requisição). Sem
/// pessoa logada, a chamada sai sem os cabeçalhos e o outro app recusa: o serviço nunca age "por ninguém".
/// </summary>
internal sealed class ServiceActorHandler(IServiceTokenSource tokens, IHttpContextAccessor http) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAsync(cancellationToken));
        if (http.HttpContext?.RequestServices is { } services && await ActorAsync(services, cancellationToken) is { } actor)
        {
            request.Headers.Remove(ServiceAuthDefaults.ActorHeader);
            request.Headers.Remove(ServiceAuthDefaults.OrganizationHeader);
            request.Headers.Add(ServiceAuthDefaults.ActorHeader, actor.Subject);
            request.Headers.Add(ServiceAuthDefaults.OrganizationHeader, actor.Organization);
        }

        return await base.SendAsync(request, cancellationToken);
    }

    /// <summary>A pessoa e a empresa da requisição, como o provedor de identidade as conhece; nulo sem login ou sem vínculo.</summary>
    private static async Task<ServiceActor?> ActorAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var user = services.GetRequiredService<IUserContext>();
        if (user.UserId is not { } userId || user.TenantId is not { } tenantId)
        {
            return null;
        }

        var cache = services.GetRequiredService<IMemoryCache>();
        var key = $"service-actor:{userId}:{tenantId}";
        if (cache.TryGetValue(key, out ServiceActor? cached) && cached is not null)
        {
            return cached;
        }

        var provider = services.GetRequiredService<IOptions<AuthOptions>>().Value.CentralProvider.ToLowerInvariant();
        var subject = await services.GetRequiredService<IIdentityDbContext>().Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .SelectMany(candidate => candidate.ExternalIdentities)
            .Where(identity => identity.Provider == provider)
            .Select(identity => identity.Subject)
            .FirstOrDefaultAsync(cancellationToken);
        var organization = await services.GetRequiredService<ITenantOrganizations>().OrganizationOfAsync(tenantId, cancellationToken);
        if (subject is null || organization is null)
        {
            return null;
        }

        var actor = new ServiceActor(subject, organization);
        cache.Set(key, actor, TimeSpan.FromMinutes(5));
        return actor;
    }
}

/// <summary>Só o token de máquina: a chamada em nome da empresa, sem pessoa.</summary>
internal sealed class ServiceTokenHandler(IServiceTokenSource tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAsync(cancellationToken));
        return await base.SendAsync(request, cancellationToken);
    }
}

/// <summary>O token de máquina pelo client_credentials, com o endpoint descoberto no provedor de identidade.</summary>
internal sealed class ClientCredentialsTokenSource(
    IHttpClientFactory clients,
    IOptions<ServiceAuthOptions> options,
    TimeProvider time,
    string authority) : IServiceTokenSource, IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;
    private string? _tokenEndpoint;

    public async ValueTask<string> GetAsync(CancellationToken cancellationToken)
    {
        if (_token is { } current && time.GetUtcNow() < _expiresAt)
        {
            return current;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_token is { } again && time.GetUtcNow() < _expiresAt)
            {
                return again;
            }

            var credentials = options.Value.Client
                ?? throw new InvalidOperationException("ServiceAuth:Client (ClientId e ClientSecret) não configurado: este app não chama outros.");
            using var http = clients.CreateClient(nameof(ClientCredentialsTokenSource));
            _tokenEndpoint ??= await DiscoverAsync(http, cancellationToken);
            using var response = await http.PostAsync(
                _tokenEndpoint,
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = credentials.ClientId,
                    ["client_secret"] = credentials.ClientSecret,
                    ["scope"] = credentials.Scope,
                }),
                cancellationToken);
            response.EnsureSuccessStatusCode();
            var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken)
                ?? throw new InvalidOperationException("O provedor de identidade não devolveu o token de serviço.");
            _token = token.AccessToken;
            // Renova um minuto antes de vencer: a chamada em andamento não leva um token vencido.
            _expiresAt = time.GetUtcNow().AddSeconds(Math.Max(token.ExpiresIn - 60, 30));
            return _token;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    private async Task<string> DiscoverAsync(HttpClient http, CancellationToken cancellationToken)
    {
        var metadata = await http.GetFromJsonAsync<DiscoveryDocument>(
            $"{authority.TrimEnd('/')}/.well-known/openid-configuration", cancellationToken);
        return metadata?.TokenEndpoint ?? throw new InvalidOperationException("O provedor de identidade não informou o endpoint de token.");
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record DiscoveryDocument([property: JsonPropertyName("token_endpoint")] string TokenEndpoint);
}
