using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;
using Foundation.Identity.AspNetCore.Tests;
using Foundation.RecordSearch.AspNetCore;
using Foundation.ServiceAuth;

namespace Foundation.RecordSearch.Tests;

internal sealed class OrderSource : IRecordSource
{
    public string Kind => "order";

    public string Label => "Pedido";

    public string? Permission => RolePermissions.OrdersRead;

    public Task<IReadOnlyList<RecordMatch>> SearchAsync(string text, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecordMatch>>(
        [
            .. Enumerable.Range(1, 20).Select(number =>
                new RecordMatch($"o{number}", $"PED-{number:0000} · {text}", RecordMatch.Line("Acme", null, "Em produção"), $"/orders/o{number}")),
        ]);
}

/// <summary>Só para quem tem uma permissão que nenhum papel do app de prova dá.</summary>
internal sealed class SecretSource : IRecordSource
{
    public string Kind => "secret";

    public string Label => "Segredo";

    public string? Permission => "secrets:read";

    public Task<IReadOnlyList<RecordMatch>> SearchAsync(string text, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecordMatch>>([new("s1", "Não devia aparecer", null, "/secrets/s1")]);
}

internal sealed class BrokenSource : IRecordSource
{
    public string Kind => "broken";

    public string Label => "Quebrada";

    public string? Permission => null;

    public Task<IReadOnlyList<RecordMatch>> SearchAsync(string text, int limit, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("fora do ar");
}

/// <summary>O app de prova responde à busca dos outros e pergunta a si mesmo como se fosse outro ("self"); "down" não responde.</summary>
public sealed class SearchApp : WebIdentityApp
{
    private const string Audience = "projeto-foundation";
    private const string Caller = "svc-sample";

    protected override string DefaultScheme => ServiceAuthDefaults.RouteScheme;

    protected override void ConfigureServices(WebApplicationBuilder builder, AuthenticationBuilder authentication)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:ProductName"] = "Fábrica",
            ["ServiceAuth:Audiences:0"] = Audience,
            [$"ServiceAuth:Callers:{Caller}"] = "sample",
            ["ServiceAuth:Services:self:BaseUrl"] = "http://localhost",
            ["ServiceAuth:Services:down:BaseUrl"] = "http://localhost",
        });
        authentication.AddFoundationServiceAuthentication(builder.Configuration, SessionAuthenticationDefaults.Scheme);
        builder.Services.PostConfigure<JwtBearerOptions>(ServiceAuthDefaults.Scheme, options =>
        {
            options.Configuration = Oidc.Configuration;
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(Oidc.Configuration);
        });
        builder.Services
            .AddRecordSource<BrokenSource>()
            .AddRecordSource<OrderSource>()
            .AddRecordSource<SecretSource>()
            .AddFoundationRecordSearchAcrossApps(builder.Configuration);
        builder.Services.AddSingleton<IServiceTokenSource>(new FakeTokens(() => Oidc.AccessToken("maquina", Audience, Caller)));
        builder.Services.AddHttpClient(ServiceClientDependencyInjection.ClientName("self"))
            .ConfigurePrimaryHttpMessageHandler(provider => ((TestServer)provider.GetRequiredService<IServer>()).CreateHandler());
        builder.Services.AddHttpClient(ServiceClientDependencyInjection.ClientName("down"))
            .ConfigurePrimaryHttpMessageHandler(() => new Unreachable());
    }

    protected override void Map(WebApplication app)
    {
        app.MapGroup("/api/v1").MapFoundationRecordSearch();
        app.MapFoundationRecordSearchForApps();
    }

    private sealed class FakeTokens(Func<string> token) : IServiceTokenSource
    {
        public ValueTask<string> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(token());
    }

    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("sem rota");
    }
}

public sealed class RecordSearchTests(SearchApp app) : IClassFixture<SearchApp>
{
    private const string Mine = "/api/v1/records/search";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void An_app_with_nothing_to_find_yet_still_starts()
    {
        var services = new ServiceCollection().AddFoundationRecordSearchAcrossApps(new ConfigurationBuilder().Build());

        Assert.Contains(services, service => service.ServiceType == typeof(RecordFinder));
    }

    [Fact]
    public async Task Finds_only_what_the_person_can_see_and_a_broken_source_does_not_take_the_others_down()
    {
        using var browser = await SignedInAsync();

        var found = await browser.GetFromJsonAsync<RecordSearchResponse>($"{Mine}?q=eixo&limit=3", Ct);

        Assert.True(found!.Available);
        Assert.Equal("Fábrica", found.App);
        var orders = Assert.Single(found.Groups);
        Assert.Equal(("order", "Pedido", 3), (orders.Kind, orders.Label, orders.Hits.Count));
        Assert.Equal(
            new RecordHit("o1", "PED-0001 · eixo", "Acme · Em produção", "/orders/o1", $"{WebIdentityApp.Front}/orders/o1"),
            orders.Hits[0]);
    }

    [Fact]
    public async Task Another_app_answers_with_the_access_the_person_has_there()
    {
        using var browser = await SignedInAsync();

        var found = await browser.GetFromJsonAsync<RecordSearchResponse>($"{Mine}/self?q=eixo%20%26%20p%C3%A1", Ct);

        Assert.True(found!.Available);
        var orders = Assert.Single(found.Groups);
        Assert.Equal(RecordSearchLimits.DefaultLimit, orders.Hits.Count);
        // O texto chega inteiro ao outro app, com acento e símbolo.
        Assert.Equal("PED-0001 · eixo & pá", orders.Hits[0].Title);
    }

    [Theory]
    [InlineData("down")]
    [InlineData("desconhecido")]
    public async Task An_app_that_does_not_answer_is_unavailable_and_not_an_error(string other)
    {
        using var browser = await SignedInAsync();

        var response = await browser.GetAsync($"{Mine}/{other}?q=eixo", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var found = await response.Content.ReadFromJsonAsync<RecordSearchResponse>(Ct);
        Assert.False(found!.Available);
        Assert.Empty(found.Groups);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/self")]
    public async Task One_letter_is_not_a_search(string other)
    {
        using var browser = await SignedInAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync($"{Mine}{other}?q=e", Ct)).StatusCode);
    }

    [Fact]
    public async Task Nobody_searches_without_a_login_or_a_known_app()
    {
        using var browser = app.Browser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync($"{Mine}?q=eixo", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync($"{Mine}/self?q=eixo", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync($"{RecordSearchRoutes.Service}?q=eixo", Ct)).StatusCode);
    }

    [Fact]
    public void Asking_for_the_same_app_twice_registers_one_client()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        services.AddFoundationServiceClient(configuration, "tasks");
        var once = services.Count;
        services.AddFoundationServiceClient(configuration, "tasks");

        Assert.Equal(once, services.Count);
    }

    /// <summary>Uma dona nova, com a empresa ligada a uma organização, logada neste navegador.</summary>
    private async Task<HttpClient> SignedInAsync()
    {
        var browser = app.Browser();
        var subject = $"sub-{Guid.CreateVersion7():N}";
        var person = new Dictionary<string, object>
        {
            ["sub"] = subject,
            ["email"] = $"{subject}@exemplo.test",
            ["email_verified"] = true,
            ["name"] = "Dona da busca",
            ["org_id"] = $"org-{Guid.CreateVersion7():N}",
        };
        var start = await browser.GetAsync($"/api/v1/auth/external/{WebIdentityApp.Provider}/start", Ct);
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        var code = app.Oidc.Authorize(start.Headers.Location!, person);
        await browser.GetAsync($"/api/v1/auth/external/{WebIdentityApp.Provider}/callback?code={code}&state={Uri.EscapeDataString(state)}", Ct);
        var signedUp = await browser.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest("Empresa da busca"), Ct);
        Assert.Equal(HttpStatusCode.OK, signedUp.StatusCode);
        return browser;
    }
}
