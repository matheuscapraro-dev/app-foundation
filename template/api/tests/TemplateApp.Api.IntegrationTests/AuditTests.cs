using System.Net;
using System.Net.Http.Json;
using TemplateApp.Application.Abstractions;
using Foundation.Audit;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;
using Foundation.Identity.Testing;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// A auditoria de mudanças que todo app recebe da plataforma. O app novo só tem a equipe para mudar; o registro do
/// app ganha a prova dele aqui (o que entra na trilha, com que nome, e o que volta da exclusão).
/// </summary>
public class AuditTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task What_changes_says_who_did_it_and_only_who_manages_reads_it()
    {
        using var owner = factory.CreateBrowser();
        await owner.RegisterAsync();
        var me = await owner.MeAsync();
        var agent = TestClient.UniqueEmail();
        await owner.PostAsJsonAsync("/api/v1/invitations", new InviteMember.Command(agent, Role.Agent), Ct);

        var invited = Assert.Single(await TrailAsync(owner), entry => entry.EntityType == "invitation" && entry.Operation == AuditOperation.Created);
        Assert.Equal((AuditActorKinds.Person, me.Id), (invited.Actor.Kind, invited.Actor.Id));

        // Quem só opera não lê a trilha; outra empresa não vê nada.
        using var member = factory.CreateBrowser();
        await member.SignInAsync(agent, $"?invite={Uri.EscapeDataString(TestMailbox.TokenFrom(await factory.Mailbox.WaitForAsync(agent, "convidou você")))}");
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/audit/trail", Ct)).StatusCode);
        using var other = factory.CreateBrowser();
        await other.RegisterAsync();
        Assert.DoesNotContain(await TrailAsync(other), entry => entry.EntityType == "invitation");

        // O que não foi excluído não tem o que restaurar.
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"/api/v1/audit/{AuditNames.Note}/{Guid.CreateVersion7()}/restore", null, Ct)).StatusCode);
    }

    private static async Task<IReadOnlyList<AuditEntryResponse>> TrailAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync<AuditSlice>("/api/v1/audit/trail?limit=100", TestClient.Json, Ct))!.Items;
}
