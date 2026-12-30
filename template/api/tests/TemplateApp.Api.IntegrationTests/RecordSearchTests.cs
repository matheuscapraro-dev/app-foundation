using System.Net;
using System.Net.Http.Json;
using Foundation.Identity.AspNetCore;
using Foundation.Identity.Testing;
using Foundation.RecordSearch;
using Foundation.ServiceAuth;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// A busca de registros da paleta: daqui e de outro app, em nome da pessoa. O app novo ainda não tem o que achar; a
/// fonte de um registro (<c>IRecordSource</c>) ganha a prova dela aqui.
/// </summary>
public class RecordSearchTests(ApiFactory factory)
{
    private const string OrganizationClaim = "org_id";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_palette_and_another_app_search_in_the_name_of_the_person_and_nobody_else_gets_in()
    {
        var email = TestClient.UniqueEmail();
        var organization = $"org-{Guid.CreateVersion7():N}";
        using var owner = factory.CreateBrowser();
        var claims = new Dictionary<string, object>(FakeOidcProvider.Person(email)) { [OrganizationClaim] = organization };
        await ApiFactory.Oidc.SignInAsync(owner, claims, "?intent=signup", cancellationToken: Ct);
        await owner.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest("Fábrica de Prova"), Ct);

        Assert.Empty((await (await owner.GetAsync("/api/v1/records/search?q=galpao", Ct)).ReadAsync<RecordSearchResponse>()).Groups);
        using var asOwner = Service(TestClient.Subject(email), organization);
        Assert.Empty((await (await asOwner.GetAsync("/api/svc/v1/records/search?q=galpao", Ct)).ReadAsync<RecordSearchResponse>()).Groups);

        using var stranger = Service("alguem-de-fora", organization);
        Assert.False((await stranger.GetAsync("/api/svc/v1/records/search?q=galpao", Ct)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync("/api/svc/v1/records/search?q=galpao", Ct)).StatusCode);
    }

    private HttpClient Service(string subject, string organization)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", ApiFactory.Oidc.AccessToken("maquina", ApiFactory.ServiceAudience, ApiFactory.ServiceClient));
        http.DefaultRequestHeaders.Add(ServiceAuthDefaults.ActorHeader, subject);
        http.DefaultRequestHeaders.Add(ServiceAuthDefaults.OrganizationHeader, organization);
        return http;
    }
}
