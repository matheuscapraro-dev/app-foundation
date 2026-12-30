using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Foundation.Application;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;
using Foundation.Identity.AspNetCore.Tests;

namespace Foundation.ServiceAuth.Tests;

/// <summary>
/// O app de prova recebe chamadas de serviço em <c>/api/svc</c> e também chama a si mesmo pelo repasse
/// (<c>/api/v1/self/…</c>), como o Sample chama o tasks: o mesmo app faz os dois lados.
/// </summary>
public sealed class ServiceApp : WebIdentityApp
{
    public const string Audience = "projeto-foundation";
    public const string Caller = "svc-sample";

    protected override string DefaultScheme => ServiceAuthDefaults.RouteScheme;

    protected override void ConfigureServices(WebApplicationBuilder builder, AuthenticationBuilder authentication)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ServiceAuth:Audiences:0"] = Audience,
            [$"ServiceAuth:Callers:{Caller}"] = "sample",
            ["ServiceAuth:Services:self:BaseUrl"] = "http://localhost",
        });
        authentication.AddFoundationServiceAuthentication(builder.Configuration, SessionAuthenticationDefaults.Scheme);
        builder.Services.PostConfigure<JwtBearerOptions>(ServiceAuthDefaults.Scheme, options =>
        {
            options.Configuration = Oidc.Configuration;
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(Oidc.Configuration);
        });
        builder.Services.AddFoundationServiceClient(builder.Configuration, "self");
        // O token de máquina vem do provedor de identidade de mentira, e o repasse chama o próprio servidor de prova.
        builder.Services.AddSingleton<IServiceTokenSource>(new FakeTokens(() => Oidc.AccessToken("svc-sample-maquina", Audience, Caller)));
        builder.Services.AddHttpClient(ServiceClientDependencyInjection.ClientName("self"))
            .ConfigurePrimaryHttpMessageHandler(provider => ((TestServer)provider.GetRequiredService<IServer>()).CreateHandler());
    }

    protected override void Map(WebApplication app)
    {
        app.MapGet("/api/svc/v1/whoami", (IUserContext user, IServiceCaller caller) =>
                $"{user.UserId}|{user.TenantId}|{caller.App}")
            .RequireAuthorization();
        app.MapGet("/api/svc/system/whoami", (IUserContext user, IServiceCaller caller, ITenantContext tenant) =>
                $"{user.UserId}|{user.TenantId}|{caller.App}|{tenant.TenantId}")
            .RequireAuthorization();
        app.MapGet("/api/svc/v1/actor", (ActorScope actors) => Describe(actors)).RequireAuthorization();
        app.MapGet("/api/svc/system/actor", (ActorScope actors) => Describe(actors)).RequireAuthorization();
        app.MapGet("/api/v1/actor", (ActorScope actors) => Describe(actors)).RequireAuthorization();
        app.MapPost("/api/svc/v1/echo", async (HttpRequest request) =>
                Results.Text(await new StreamReader(request.Body).ReadToEndAsync(), "application/json"))
            .RequireAuthorization();
        app.MapGroup("/api/v1").MapFoundationServiceProxy("/self", "self");
    }

    private static string Describe(ActorScope actors) =>
        actors.Current is { } actor ? $"{actor.Kind}|{actor.UserId}|{actor.Origin}" : "ninguém";

    private sealed class FakeTokens(Func<string> token) : IServiceTokenSource
    {
        public ValueTask<string> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(token());
    }
}

/// <summary>
/// Um app chama outro em nome de uma pessoa: o token de máquina de um app conhecido, a pessoa e a
/// empresa nos cabeçalhos; quem recebe age como a pessoa, na empresa da organização. E o repasse leva a
/// tela de um app às rotas de serviço do outro, com o mesmo login.
/// </summary>
public sealed class ServiceAuthTests(ServiceApp app) : IClassFixture<ServiceApp>
{
    private const string OrganizationClaim = "org_id";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_known_app_acts_as_the_person_in_the_company_of_the_organization()
    {
        var (subject, organization, me) = await SignUpAsync();
        using var http = app.Browser();

        var response = await SendAsync(http, app.Oidc.AccessToken("maquina", ServiceApp.Audience, ServiceApp.Caller), subject, organization);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"{me.Id}|{me.Tenant.Id}|sample", await response.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData("svc-desconhecido", ServiceApp.Audience)]
    [InlineData(ServiceApp.Caller, "outra-audiencia")]
    public async Task An_unknown_app_or_another_audience_is_refused(string client, string audience)
    {
        var (subject, organization, _) = await SignUpAsync();
        using var http = app.Browser();

        var response = await SendAsync(http, app.Oidc.AccessToken("maquina", audience, client), subject, organization);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Without_the_person_or_with_a_company_that_is_not_here_it_is_refused()
    {
        var (subject, _, _) = await SignUpAsync();
        using var http = app.Browser();
        var token = app.Oidc.AccessToken("maquina", ServiceApp.Audience, ServiceApp.Caller);

        var noActor = await SendAsync(http, token, subject: null, organization: null);
        var otherCompany = await SendAsync(http, token, subject, $"org-{Guid.CreateVersion7():N}");

        Assert.Equal(HttpStatusCode.Unauthorized, noActor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherCompany.StatusCode);
        Assert.Contains(ServiceAuthErrors.CompanyNotHere.Code, await otherCompany.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_the_system_route_a_known_app_acts_for_the_company_without_a_person()
    {
        var (subject, organization, me) = await SignUpAsync();
        using var http = app.Browser();
        var token = app.Oidc.AccessToken("maquina", ServiceApp.Audience, ServiceApp.Caller);

        var company = await SendAsync(http, token, subject: null, organization, "/api/svc/system/whoami");
        var noCompany = await SendAsync(http, token, subject, organization: null, "/api/svc/system/whoami");
        var personRouteWithoutPerson = await SendAsync(http, token, subject: null, organization);

        Assert.Equal(HttpStatusCode.OK, company.StatusCode);
        // A empresa vale no escopo (o filtro do banco) mesmo sem pessoa.
        Assert.Equal($"|{me.Tenant.Id}|sample|{me.Tenant.Id}", await company.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, noCompany.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, personRouteWithoutPerson.StatusCode);
    }

    [Fact]
    public async Task What_another_app_changes_goes_with_its_name_and_the_person_it_called_for()
    {
        var (subject, organization, me) = await SignUpAsync();
        using var http = app.Browser();
        var token = app.Oidc.AccessToken("maquina", ServiceApp.Audience, ServiceApp.Caller);

        var forPerson = await SendAsync(http, token, subject, organization, "/api/svc/v1/actor");
        var forCompany = await SendAsync(http, token, subject: null, organization, "/api/svc/system/actor");

        Assert.Equal($"{ActorKinds.Integration}|{me.Id}|sample", await forPerson.Content.ReadAsStringAsync(Ct));
        Assert.Equal($"{ActorKinds.Integration}||sample", await forCompany.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_proxy_takes_the_logged_in_person_to_the_other_app()
    {
        using var browser = app.Browser();
        var (_, _, me) = await SignUpAsync(browser);

        var who = await browser.GetAsync("/api/v1/self/whoami", Ct);
        var echo = await browser.PostAsJsonAsync("/api/v1/self/echo", new { title = "Ligar para o cliente" }, Ct);

        Assert.Equal(HttpStatusCode.OK, who.StatusCode);
        Assert.Equal($"{me.Id}|{me.Tenant.Id}|sample", await who.Content.ReadAsStringAsync(Ct));
        Assert.Contains("Ligar para o cliente", await echo.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_proxy_is_only_for_who_is_logged_in()
    {
        using var browser = app.Browser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/self/whoami", Ct)).StatusCode);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient http, string token, string? subject, string? organization, string path = "/api/svc/v1/whoami")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new("Bearer", token);
        if (subject is not null)
        {
            request.Headers.Add(ServiceAuthDefaults.ActorHeader, subject);
        }

        if (organization is not null)
        {
            request.Headers.Add(ServiceAuthDefaults.OrganizationHeader, organization);
        }

        return await http.SendAsync(request, Ct);
    }

    /// <summary>Uma dona nova, com a empresa ligada a uma organização, entrando pelo navegador (fica logada nele).</summary>
    private async Task<(string Subject, string Organization, CurrentUserResponse Me)> SignUpAsync(HttpClient? browser = null)
    {
        using var own = browser is null ? app.Browser() : null;
        var client = browser ?? own!;
        var subject = $"sub-{Guid.CreateVersion7():N}";
        var organization = $"org-{Guid.CreateVersion7():N}";
        var person = new Dictionary<string, object>
        {
            ["sub"] = subject,
            ["email"] = $"{subject}@exemplo.test",
            ["email_verified"] = true,
            ["name"] = "Dona do serviço",
            [OrganizationClaim] = organization,
        };

        var start = await client.GetAsync($"/api/v1/auth/external/{WebIdentityApp.Provider}/start", Ct);
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        var code = app.Oidc.Authorize(start.Headers.Location!, person);
        await client.GetAsync($"/api/v1/auth/external/{WebIdentityApp.Provider}/callback?code={code}&state={Uri.EscapeDataString(state)}", Ct);
        var signedUp = await client.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest("Empresa do serviço"), Ct);
        Assert.Equal(HttpStatusCode.OK, signedUp.StatusCode);
        var me = await client.GetFromJsonAsync<CurrentUserResponse>("/api/v1/auth/me", ServiceJson.Options, Ct);
        return (subject, organization, me!);
    }
}

internal static class ServiceJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
