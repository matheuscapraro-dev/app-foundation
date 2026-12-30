using System.Net;
using System.Net.Http.Json;
using Foundation.Help;
using Foundation.Labels;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// As etiquetas, as visões salvas e a ajuda que todo app recebe da plataforma. O app novo não tem lista
/// (Application/Organize/AppLists): só as etiquetas soltas existem e nenhuma lista tem visão.
/// </summary>
public class OrganizeTests(ApiFactory factory)
{
    private static readonly string[] TaskScope = ["task"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Loose_labels_work_from_day_one_and_groups_wait_for_a_list()
    {
        using var browser = factory.CreateBrowser();
        await browser.RegisterAsync();

        var created = await browser.PostAsJsonAsync("/api/v1/labels", new { name = "Urgente", color = "Red" }, Ct);
        var group = await browser.PostAsJsonAsync("/api/v1/label-groups", new { name = "Segmento", selection = "One", scopes = TaskScope, required = false }, Ct);
        var catalog = await (await browser.GetAsync("/api/v1/labels", Ct)).ReadAsync<LabelCatalogResponse>();

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        await group.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Empty(catalog.Scopes);
        Assert.Equal(["Urgente"], catalog.Labels.Select(label => label.Name));
    }

    [Fact]
    public async Task Without_a_list_there_are_no_saved_views()
    {
        using var browser = factory.CreateBrowser();
        await browser.RegisterAsync();

        await (await browser.GetAsync("/api/v1/saved-views?board=tasks", Ct)).ReadProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Setup_steps_follow_the_data_and_the_help_remembers_the_person()
    {
        using var browser = factory.CreateBrowser();
        await browser.RegisterAsync();

        var before = await (await browser.GetAsync("/api/v1/help/setup", Ct)).ReadAsync<SetupProgressResponse>();
        await browser.PostAsJsonAsync("/api/v1/labels", new { name = "Urgente", color = "Red" }, Ct);
        var after = await (await browser.GetAsync("/api/v1/help/setup", Ct)).ReadAsync<SetupProgressResponse>();
        var state = await (await browser.PutAsJsonAsync("/api/v1/help/state", new { dismissSetupCard = true }, Ct)).ReadAsync<HelpStateResponse>();

        Assert.Equal(["team", "labels"], before.Steps.Select(step => step.Id));
        Assert.Equal((0, 2), (before.Done, before.Total));
        Assert.Equal(1, after.Done);
        Assert.True(state.SetupCardDismissed);
    }

    [Fact]
    public async Task Without_a_session_labels_views_and_help_answer_401()
    {
        using var browser = factory.CreateBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/labels", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/saved-views?board=tasks", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/help/state", Ct)).StatusCode);
    }
}
