using System.Net;
using System.Net.Http.Json;
using TemplateApp.Domain.Identity;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// A porta de entrada que todo app recebe da plataforma: criar a empresa entrando pelo provedor de identidade,
/// sair, convidar a equipe e o registro de quem usa o app.
/// </summary>
public class IdentityTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_person_signs_up_through_the_foundation_id_and_becomes_the_owner()
    {
        using var browser = factory.CreateBrowser();
        var email = TestClient.UniqueEmail();

        var me = await browser.RegisterAsync(email, "Fábrica de Prova");

        Assert.Equal("Fábrica de Prova", me.Tenant.Name);
        Assert.Equal(Role.Owner, me.Role);
        Assert.Contains(Permissions.UsersManage, me.Permissions);
        Assert.Contains(Permissions.AppUse, me.Permissions);
        Assert.Equal(me.Tenant.Id, (await browser.MeAsync()).Tenant.Id);
    }

    [Fact]
    public async Task Without_a_session_the_api_answers_401_with_a_stable_code()
    {
        using var browser = factory.CreateBrowser();

        var response = await browser.GetAsync("/api/v1/auth/me", Ct);

        Assert.Equal("auth.not_authenticated", (await response.ReadProblemAsync(HttpStatusCode.Unauthorized)).Code);
    }

    [Fact]
    public async Task Signing_out_ends_the_session_and_sends_the_browser_to_the_foundation_id()
    {
        using var browser = factory.CreateBrowser();
        await browser.RegisterAsync();

        var logout = await (await browser.PostAsync("/api/v1/auth/logout", null, Ct)).ReadAsync<LogoutResponse>();
        var after = await browser.GetAsync("/api/v1/auth/me", Ct);

        Assert.StartsWith("https://idp.test/end_session", logout.RedirectUrl, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task The_owner_invites_someone_who_signs_in_through_the_link_and_joins_with_the_role()
    {
        using var owner = factory.CreateBrowser();
        var ownerMe = await owner.RegisterAsync(companyName: "Fábrica do Convite");
        var invitee = TestClient.UniqueEmail();

        var invited = await owner.PostAsJsonAsync("/api/v1/invitations", new InviteMember.Command(invitee, Role.Manager), Ct);
        Assert.Equal(HttpStatusCode.OK, invited.StatusCode);
        var email = await factory.Mailbox.WaitForAsync(invitee, "convidou você");
        Assert.Contains("Fábrica do Convite", email.Subject, StringComparison.Ordinal);
        Assert.Contains($"{ApiFactory.AllowedOrigin}/invite?token=", email.Text, StringComparison.Ordinal);
        var token = TestMailbox.TokenFrom(email);

        using var newcomer = factory.CreateBrowser();
        var callback = await newcomer.SignInAsync(invitee, $"?invite={Uri.EscapeDataString(token)}");
        Assert.Equal($"{ApiFactory.AllowedOrigin}/", callback.Headers.Location!.AbsoluteUri);
        var me = await newcomer.MeAsync();

        Assert.Equal(ownerMe.Tenant.Id, me.Tenant.Id);
        Assert.Equal(Role.Manager, me.Role);
        var team = (await newcomer.GetFromJsonAsync<List<TeamMemberResponse>>("/api/v1/team", TestClient.Json, Ct))!;
        Assert.Equal(2, team.Count);
    }

    [Fact]
    public async Task Listing_the_team_costs_the_same_queries_however_big_it_is()
    {
        using var owner = factory.CreateBrowser();
        await owner.RegisterAsync();
        var alone = (await owner.GetAsync("/api/v1/team", Ct)).DatabaseQueries();

        for (var person = 0; person < 3; person++)
        {
            var email = TestClient.UniqueEmail();
            await owner.PostAsJsonAsync("/api/v1/invitations", new InviteMember.Command(email, Role.Agent), Ct);
            var token = TestMailbox.TokenFrom(await factory.Mailbox.WaitForAsync(email, "convidou você"));
            using var newcomer = factory.CreateBrowser();
            await newcomer.SignInAsync(email, $"?invite={Uri.EscapeDataString(token)}");
        }

        var team = await owner.GetAsync("/api/v1/team", Ct);

        Assert.Equal(4, (await team.ReadAsync<List<TeamMemberResponse>>()).Count);
        Assert.Equal(alone, team.DatabaseQueries());
    }

    [Fact]
    public async Task Only_who_manages_the_team_sees_emails_and_roles()
    {
        using var owner = factory.CreateBrowser();
        await owner.RegisterAsync();
        var agent = TestClient.UniqueEmail();
        await owner.PostAsJsonAsync("/api/v1/invitations", new InviteMember.Command(agent, Role.Agent), Ct);
        var token = TestMailbox.TokenFrom(await factory.Mailbox.WaitForAsync(agent, "convidou você"));
        using var agentBrowser = factory.CreateBrowser();
        await agentBrowser.SignInAsync(agent, $"?invite={Uri.EscapeDataString(token)}");

        var members = await agentBrowser.GetAsync("/api/v1/members", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, members.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/members", Ct)).StatusCode);
    }
}
