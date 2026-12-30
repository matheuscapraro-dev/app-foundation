using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;

namespace Foundation.Identity.AspNetCore.Tests;

/// <summary>
/// O caminho do navegador inteiro: começar o login na API, "entrar" no provedor de identidade de mentira, voltar,
/// concluir o cadastro, usar o cookie, sair e ser derrubado pelo aviso do provedor.
/// </summary>
public sealed class IdentityWebTests(WebIdentityApp app) : IClassFixture<WebIdentityApp>
{
    /// <summary>Como a API responde: enums por nome.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_person_signs_up_through_the_provider_and_the_cookie_opens_the_api()
    {
        using var browser = app.Browser();
        var person = Person("dona");

        var back = await SignInAsync(browser, person);
        Assert.Equal($"{WebIdentityApp.Front}/signup/finish", back.Headers.Location!.ToString());

        var pending = await browser.GetFromJsonAsync<PendingSignupResponse>("/api/v1/auth/signup/external", Ct);
        Assert.Equal(person["email"], pending!.Email);

        var signedUp = await browser.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest("Oficina Norte"), Ct);
        Assert.Equal(HttpStatusCode.OK, signedUp.StatusCode);
        Assert.Contains(signedUp.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("app_session=", StringComparison.Ordinal) && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        var me = await browser.GetFromJsonAsync<CurrentUserResponse>("/api/v1/auth/me", Json, Ct);
        Assert.Equal("Oficina Norte", me!.Tenant.Name);
        Assert.Equal(Role.Owner, me.Role);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/v1/orders", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/v1/members", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/v1/team", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_big_id_token_still_fits_in_the_browser_for_the_signup()
    {
        // O provedor de verdade manda muito mais que o de prova (organização, papéis, perfil): o bilhete do
        // cadastro guarda o id_token e passava dos 4 KB que o navegador aceita por cookie.
        using var browser = app.Browser();
        var person = Person("grande");
        person["urn:zitadel:iam:org:project:roles"] = new string('r', 3000);

        await SignInAsync(browser, person);

        var pending = await browser.GetAsync("/api/v1/auth/signup/external", Ct);
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
        var signedUp = await browser.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest("Empresa grande"), Ct);
        Assert.Equal(HttpStatusCode.OK, signedUp.StatusCode);
    }

    [Fact]
    public async Task Coming_back_goes_to_the_page_asked_for_and_never_to_another_site()
    {
        var person = Person("volta");
        await SignUpAsync(person);

        using var inside = app.Browser();
        var back = await SignInAsync(inside, person, "?returnTo=%2Fpedidos%2F7");
        Assert.Equal($"{WebIdentityApp.Front}/pedidos/7", back.Headers.Location!.ToString());

        using var other = app.Browser();
        var outside = await SignInAsync(other, person, "?returnTo=%2F%2Fsite-malicioso.example");
        Assert.Equal($"{WebIdentityApp.Front}/", outside.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Cancelling_at_the_provider_returns_to_login_with_a_code()
    {
        using var browser = app.Browser();
        var start = await browser.GetAsync($"/api/v1/auth/external/{WebIdentityApp.Provider}/start", Ct);
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();

        var back = await browser.GetAsync(
            $"/api/v1/auth/external/{WebIdentityApp.Provider}/callback?error=access_denied&state={Uri.EscapeDataString(state)}",
            Ct);

        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        Assert.Equal($"{WebIdentityApp.Front}/login?error=auth.external_cancelled", back.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Without_a_session_the_api_answers_401_and_signup_without_a_ticket_has_expired()
    {
        using var browser = app.Browser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/members", Ct)).StatusCode);
        var signup = await browser.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest("Sem bilhete"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, signup.StatusCode);
        Assert.Contains(AuthErrors.SignupExpired.Code, await signup.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logging_out_ends_the_session_and_points_to_the_provider_exit()
    {
        using var browser = app.Browser();
        await SignUpAsync(Person("sai"), browser);

        var logout = await browser.PostAsync("/api/v1/auth/logout", content: null, Ct);
        var body = await logout.Content.ReadFromJsonAsync<LogoutResponse>(Ct);

        Assert.StartsWith($"{FakeOidcProvider.Issuer}/end_session?", body!.RedirectUrl, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString($"{WebIdentityApp.Front}/login?reason=signed_out"), body.RedirectUrl, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_provider_ends_the_session_by_a_signed_notice_and_a_forged_one_is_refused()
    {
        using var browser = app.Browser();
        var person = Person("aviso");
        person["sid"] = $"sid-{Guid.CreateVersion7():N}";
        await SignUpAsync(person, browser);
        var notice = $"/api/v1/auth/external/{WebIdentityApp.Provider}/backchannel-logout";

        var forged = await browser.PostAsync(notice, Form(app.Oidc.LogoutToken((string)person["sid"], subject: null, signWithWrongKey: true)), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/v1/auth/me", Ct)).StatusCode);

        var real = await browser.PostAsync(notice, Form(app.Oidc.LogoutToken((string)person["sid"], subject: null)), Ct);
        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_company_takes_the_organization_of_its_owner_and_an_organization_has_one_company_here()
    {
        var organization = $"org-{Guid.CreateVersion7():N}";
        using var browser = app.Browser();
        var owner = Person("organizacao");
        owner[OrganizationClaim] = organization;
        await SignUpAsync(owner, browser);
        var me = await browser.GetFromJsonAsync<CurrentUserResponse>("/api/v1/auth/me", Json, Ct);
        Assert.Equal(organization, await app.OrganizationOfAsync(me!.Tenant.Id));

        using var other = app.Browser();
        var colleague = Person("colega");
        colleague[OrganizationClaim] = organization;
        await SignInAsync(other, colleague);
        var second = await other.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest("Outra empresa"), Ct);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains(AuthErrors.CompanyAlreadyUsesApp.Code, await second.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_company_from_before_the_link_takes_the_organization_when_its_owner_comes_back()
    {
        var person = Person("antes");
        var me = await app.SignUpDirectlyAsync(
            new ExternalIdentityInfo(WebIdentityApp.Provider, (string)person["sub"], (string)person["email"], EmailVerified: true, Name: "Dona antes"),
            "Empresa antiga");
        Assert.Null(await app.OrganizationOfAsync(me.Tenant.Id));

        var organization = $"org-{Guid.CreateVersion7():N}";
        person[OrganizationClaim] = organization;
        using var browser = app.Browser();
        var back = await SignInAsync(browser, person);

        Assert.Equal($"{WebIdentityApp.Front}/", back.Headers.Location!.ToString());
        Assert.Equal(organization, await app.OrganizationOfAsync(me.Tenant.Id));
    }

    [Fact]
    public async Task The_ecosystem_apps_are_those_of_the_signed_in_person_and_closed_to_strangers()
    {
        using var stranger = app.Browser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/v1/auth/apps", Ct)).StatusCode);

        using var browser = app.Browser();
        var person = Person("apps");
        await SignUpAsync(person, browser);

        var response = await browser.GetFromJsonAsync<EcosystemAppsResponse>("/api/v1/auth/apps", Json, Ct);

        Assert.Equal(["app", (string)person["sub"]], response!.Apps.Select(item => item.Id));
        Assert.True(response.Apps[0].Current);
        Assert.Equal("https://vizinho.test/", response.Apps[1].Url);
    }

    private const string OrganizationClaim = "org_id";

    private static Dictionary<string, object> Person(string name) => new()
    {
        ["sub"] = $"sub-{name}-{Guid.CreateVersion7():N}",
        ["email"] = $"{name}-{Guid.CreateVersion7():N}@exemplo.test",
        ["email_verified"] = true,
        ["name"] = $"Dona {name}",
    };

    private static FormUrlEncodedContent Form(string logoutToken) =>
        new(new Dictionary<string, string> { ["logout_token"] = logoutToken });

    private async Task SignUpAsync(Dictionary<string, object> person, HttpClient? browser = null)
    {
        using var own = browser is null ? app.Browser() : null;
        var client = browser ?? own!;
        await SignInAsync(client, person);
        var signedUp = await client.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest($"Empresa {person["name"]}"), Ct);
        Assert.Equal(HttpStatusCode.OK, signedUp.StatusCode);
    }

    /// <summary>Começa na API, "entra" no provedor e volta pela URL de retorno. Devolve o redirecionamento final.</summary>
    private async Task<HttpResponseMessage> SignInAsync(HttpClient browser, Dictionary<string, object> person, string startQuery = "")
    {
        var start = await browser.GetAsync($"/api/v1/auth/external/{WebIdentityApp.Provider}/start{startQuery}", Ct);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var authorize = start.Headers.Location!;
        var state = QueryHelpers.ParseQuery(authorize.Query)["state"].ToString();
        var code = app.Oidc.Authorize(authorize, person);

        var callback = await browser.GetAsync(
            $"/api/v1/auth/external/{WebIdentityApp.Provider}/callback?code={code}&state={Uri.EscapeDataString(state)}",
            Ct);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        return callback;
    }
}
