using System.Net;
using System.Net.Http.Json;
using Foundation.Files;
using Foundation.Notes;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// As notas que todo app recebe da plataforma. O app novo não tem registro com notas
/// (Application/Notes/AppNoteTargets): qualquer alvo é "não encontrado", e o resto já responde.
/// </summary>
public class NotesTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_target_the_app_does_not_know_has_no_notes()
    {
        using var browser = factory.CreateBrowser();
        await browser.RegisterAsync();

        var list = await browser.GetAsync("/api/v1/notes?target=templateapp%2Ftask%2F" + Guid.NewGuid(), Ct);
        var write = await browser.PostAsJsonAsync("/api/v1/notes", new { target = "templateapp/task/" + Guid.NewGuid(), body = "oi" }, Ct);

        await list.ReadProblemAsync(HttpStatusCode.NotFound);
        await write.ReadProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_signed_in_person_can_be_mentioned_and_sees_the_file_rules()
    {
        using var browser = factory.CreateBrowser();
        var me = await browser.RegisterAsync();

        var mentionable = await (await browser.GetAsync("/api/v1/notes/mentionable", Ct)).ReadAsync<List<MentionablePersonResponse>>();
        var policy = await (await browser.GetAsync("/api/v1/notes/uploads/policy", Ct)).ReadAsync<FilePolicyResponse>();

        Assert.Contains(mentionable, person => person.Id == me.Id);
        Assert.Equal(NoteNames.AttachmentPurpose, policy.Purpose);
    }

    [Fact]
    public async Task Without_a_session_the_notes_answer_401()
    {
        using var browser = factory.CreateBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/notes/mentionable", Ct)).StatusCode);
    }
}
