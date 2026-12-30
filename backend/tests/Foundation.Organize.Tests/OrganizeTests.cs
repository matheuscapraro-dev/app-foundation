using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Domain;
using Foundation.Help;
using Foundation.Labels;
using Foundation.Views;

namespace Foundation.Organize.Tests;

/// <summary>Etiquetas, visões salvas e a ajuda de ponta a ponta, com as permissões dadas pelo app.</summary>
public sealed class OrganizeTests(OrganizeApp app) : IClassFixture<OrganizeApp>
{
    private const string Reader = TestPermissions.Read;
    private const string Editor = TestPermissions.Read + "," + TestPermissions.Write;
    private const string Admin = TestPermissions.Read + "," + TestPermissions.Write + "," + TestPermissions.Manage;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Loose_labels_are_for_editors_and_groups_are_for_whoever_configures_the_company()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana");
        var ana = people[0];

        // Quem só lê não cria; quem edita cria a etiqueta solta; o nome não repete (nem com acento ou caixa).
        await SendAsync(HttpMethod.Post, "/labels", ana, tenant, Reader, new LabelInput("Urgente", PaletteColor.Red), HttpStatusCode.Forbidden);
        var urgent = await SendAsync<LabelResponse>(HttpMethod.Post, "/labels", ana, tenant, Editor, new LabelInput(" Urgênte ", PaletteColor.Red));
        Assert.Equal("Urgênte", urgent.Name);
        await SendAsync(HttpMethod.Post, "/labels", ana, tenant, Editor, new LabelInput("urgente", PaletteColor.Blue), HttpStatusCode.BadRequest);

        // Grupo só para quem configura, e só em escopos do app.
        var segment = new LabelGroupInput("Segmento", LabelSelection.One, ["task"], Required: true);
        await SendAsync(HttpMethod.Post, "/label-groups", ana, tenant, Editor, segment, HttpStatusCode.Forbidden);
        await SendAsync(HttpMethod.Post, "/label-groups", ana, tenant, Admin, segment with { Scopes = ["deal"] }, HttpStatusCode.BadRequest);
        var group = await SendAsync<LabelGroupResponse>(HttpMethod.Post, "/label-groups", ana, tenant, Admin, segment);
        var retail = await SendAsync<LabelResponse>(HttpMethod.Post, $"/label-groups/{group.Id}/labels", ana, tenant, Admin, new LabelInput("Varejo", PaletteColor.Green));

        // O mesmo nome vale em outro grupo (o de uma solta não conta).
        await SendAsync(HttpMethod.Post, $"/label-groups/{group.Id}/labels", ana, tenant, Admin, new LabelInput("Urgente", PaletteColor.Amber));

        var catalog = await SendAsync<LabelCatalogResponse>(HttpMethod.Get, "/labels", ana, tenant, Reader);
        Assert.Equal(["task", "project"], catalog.Scopes.Select(scope => scope.Id));
        Assert.Equal(3, catalog.MaxPerItem);
        Assert.Equal(["Segmento"], catalog.Groups.Select(candidate => candidate.Name));
        Assert.Equal(3, catalog.Labels.Count);
        Assert.Contains(catalog.Labels, label => label.Id == retail.Id && label.GroupId == group.Id);

        // Renomear é de quem configura; tirar o grupo leva as etiquetas dele.
        await SendAsync(HttpMethod.Put, $"/labels/{urgent.Id}", ana, tenant, Editor, new LabelInput("Já", PaletteColor.Red), HttpStatusCode.Forbidden);
        await SendAsync(HttpMethod.Delete, $"/label-groups/{group.Id}", ana, tenant, Admin, null, HttpStatusCode.NoContent);
        catalog = await SendAsync<LabelCatalogResponse>(HttpMethod.Get, "/labels", ana, tenant, Reader);
        Assert.Equal([urgent.Id], catalog.Labels.Select(label => label.Id));
        Assert.Empty(catalog.Groups);
    }

    [Fact]
    public async Task Item_labels_follow_the_group_rules_and_count_in_the_catalog()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana");
        var ana = people[0];
        var segment = await SendAsync<LabelGroupResponse>(HttpMethod.Post, "/label-groups", ana, tenant, Admin, new LabelGroupInput("Segmento", LabelSelection.One, ["task"], Required: true));
        var retail = await SendAsync<LabelResponse>(HttpMethod.Post, $"/label-groups/{segment.Id}/labels", ana, tenant, Admin, new LabelInput("Varejo", PaletteColor.Green));
        var industry = await SendAsync<LabelResponse>(HttpMethod.Post, $"/label-groups/{segment.Id}/labels", ana, tenant, Admin, new LabelInput("Indústria", PaletteColor.Blue));
        var urgent = await SendAsync<LabelResponse>(HttpMethod.Post, "/labels", ana, tenant, Editor, new LabelInput("Urgente", PaletteColor.Red));
        var task = Guid.NewGuid();

        var outcome = await app.InTenantAsync(tenant, async services =>
        {
            var labels = services.GetRequiredService<ItemLabels>();
            var rules = services.GetRequiredService<LabelRules>();
            var db = services.GetRequiredService<ILabelsDbContext>();

            var required = await rules.CheckRequiredAsync("task", [urgent.Id], Ct);
            var twoOfOne = await labels.SetAsync("task", task, [retail.Id, industry.Id], Ct);
            var outOfScope = await labels.SetAsync("project", Guid.NewGuid(), [retail.Id], Ct);
            var unknown = await labels.SetAsync("task", task, [Guid.NewGuid()], Ct);

            var first = await labels.SetAsync("task", task, [retail.Id, urgent.Id], Ct);
            await db.SaveChangesAsync(Ct);
            var second = await labels.SetAsync("task", task, [industry.Id, urgent.Id], Ct);
            await db.SaveChangesAsync(Ct);
            var current = await labels.OfAsync("task", [task, Guid.NewGuid()], Ct);
            var tagged = labels.Tagged("task", urgent.Id).ToList();
            var covered = await rules.CheckRequiredAsync("task", current[task], Ct);
            return (required, twoOfOne, outOfScope, unknown, first, second, current, tagged, covered);
        });

        Assert.Equal("labels.required", outcome.required.Error.Code);
        Assert.Equal("Escolha segmento antes de seguir.", outcome.required.Error.Message);
        Assert.Contains("só uma", outcome.twoOfOne.Error.Details!["labelIds"][0], StringComparison.Ordinal);
        Assert.Contains("não valem aqui", outcome.outOfScope.Error.Details!["labelIds"][0], StringComparison.Ordinal);
        Assert.Contains("não existe mais", outcome.unknown.Error.Details!["labelIds"][0], StringComparison.Ordinal);
        Assert.Equal(["Urgente", "Varejo"], outcome.first.Value.Added);
        Assert.Equal(["Indústria"], outcome.second.Value.Added);
        Assert.Equal(["Varejo"], outcome.second.Value.Removed);
        Assert.Equal([industry.Id, urgent.Id], outcome.current[task]);
        Assert.Single(outcome.current);
        Assert.Equal([task], outcome.tagged);
        Assert.True(outcome.covered.IsSuccess);

        // O limite por registro é do app (3 aqui).
        var tooMany = await app.InTenantAsync(tenant, services => services.GetRequiredService<LabelRules>()
            .CheckChoiceAsync("task", [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()], Ct));
        Assert.Contains("no máximo 3", tooMany.Error.Details!["labelIds"][0], StringComparison.Ordinal);

        var catalog = await SendAsync<LabelCatalogResponse>(HttpMethod.Get, "/labels", ana, tenant, Reader);
        Assert.Equal(1, catalog.Labels.Single(label => label.Id == urgent.Id).UsageCount);
        Assert.Equal(0, catalog.Labels.Single(label => label.Id == retail.Id).UsageCount);

        // Tirar a etiqueta tira dos registros.
        await SendAsync(HttpMethod.Delete, $"/labels/{urgent.Id}", ana, tenant, Admin, null, HttpStatusCode.NoContent);
        var after = await app.InTenantAsync(tenant, services => services.GetRequiredService<ItemLabels>().OfAsync("task", [task], Ct));
        Assert.Equal([industry.Id], after[task]);
    }

    [Fact]
    public async Task Personal_views_are_private_and_team_views_belong_to_whoever_configures()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana", "Bia");
        var (ana, bia) = (people[0], people[1]);

        var mine = await SendAsync<SavedViewResponse>(HttpMethod.Post, "/saved-views", ana, tenant, Reader, new SavedViewInput("tasks", "Minhas urgentes", "?label=urgente", Shared: false));
        Assert.Equal("label=urgente", mine.Query);
        Assert.True(mine.Mine);
        await SendAsync(HttpMethod.Post, "/saved-views", ana, tenant, Reader, new SavedViewInput("tasks", "Da equipe", "a=1", Shared: true), HttpStatusCode.Forbidden);
        await SendAsync(HttpMethod.Post, "/saved-views", ana, tenant, Reader, new SavedViewInput("deals", "Outra lista", "a=1", Shared: false), HttpStatusCode.BadRequest);
        var team = await SendAsync<SavedViewResponse>(HttpMethod.Post, "/saved-views", bia, tenant, Admin, new SavedViewInput("tasks", "Atrasadas", "late=true", Shared: true));

        // Ana vê a da equipe primeiro e a dela; Bia não vê a de Ana.
        var forAna = await SendAsync<List<SavedViewResponse>>(HttpMethod.Get, "/saved-views?board=tasks", ana, tenant, Reader);
        Assert.Equal(["Atrasadas", "Minhas urgentes"], forAna.Select(view => view.Name));
        var forBia = await SendAsync<List<SavedViewResponse>>(HttpMethod.Get, "/saved-views?board=tasks", bia, tenant, Reader);
        Assert.Equal([team.Id], forBia.Select(view => view.Id));
        await SendAsync(HttpMethod.Delete, $"/saved-views/{mine.Id}", bia, tenant, Admin, null, HttpStatusCode.NotFound);

        // A da equipe só muda com a permissão; a própria, sim.
        await SendAsync(HttpMethod.Put, $"/saved-views/{team.Id}", ana, tenant, Reader, new SavedViewUpdate("Minha agora", "x=1"), HttpStatusCode.Forbidden);
        var renamed = await SendAsync<SavedViewResponse>(HttpMethod.Put, $"/saved-views/{mine.Id}", ana, tenant, Reader, new SavedViewUpdate("Urgentes", "label=urgente&sort=due"));
        Assert.Equal("Urgentes", renamed.Name);
        await SendAsync(HttpMethod.Delete, $"/saved-views/{mine.Id}", ana, tenant, Reader, null, HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Setup_steps_come_from_the_data_and_the_help_state_follows_the_person()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana", "Bia");
        var (ana, bia) = (people[0], people[1]);

        // Quem só lê vê o passo da empresa sem poder fazer, e não vê o pessoal; o indisponível some.
        var forReader = await SendAsync<SetupProgressResponse>(HttpMethod.Get, "/help/setup", bia, tenant, Reader);
        var step = Assert.Single(forReader.Steps);
        Assert.Equal(("labels", false, false), (step.Id, step.Done, step.CanDo));

        await SendAsync(HttpMethod.Post, "/labels", ana, tenant, Editor, new LabelInput("Urgente", PaletteColor.Red));
        var forAdmin = await SendAsync<SetupProgressResponse>(HttpMethod.Get, "/help/setup", ana, tenant, Admin);
        Assert.Equal(["labels", "first-view"], forAdmin.Steps.Select(candidate => candidate.Id));
        Assert.Equal((1, 2), (forAdmin.Done, forAdmin.Total));
        Assert.True(forAdmin.Steps[0].CanDo);

        // O estado da ajuda: nasce na primeira mudança, a novidade nunca volta para trás e não vem do futuro.
        Assert.Equal(new HelpStateResponse(false, null), await SendAsync<HelpStateResponse>(HttpMethod.Get, "/help/state", ana, tenant, Reader));
        await SendAsync(HttpMethod.Put, "/help/state", ana, tenant, Reader, new UpdateHelpState(DismissSetupCard: true, LastSeenNews: new DateOnly(2026, 10, 20)));
        var state = await SendAsync<HelpStateResponse>(HttpMethod.Put, "/help/state", ana, tenant, Reader, new UpdateHelpState(LastSeenNews: new DateOnly(2026, 10, 1)));
        Assert.Equal(new HelpStateResponse(true, new DateOnly(2026, 10, 20)), state);
        await SendAsync(HttpMethod.Put, "/help/state", ana, tenant, Reader, new UpdateHelpState(LastSeenNews: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5))), HttpStatusCode.BadRequest);
        Assert.Equal(new HelpStateResponse(false, null), await SendAsync<HelpStateResponse>(HttpMethod.Get, "/help/state", bia, tenant, Reader));
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, Guid user, Guid tenant, string permissions, object? body = null)
    {
        var response = await SendAsync(method, path, user, tenant, permissions, body);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, Guid user, Guid tenant, string permissions, object? body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var content = body is null ? null : JsonContent.Create(body, body.GetType(), options: Json);
        var response = await app.Client.SendAsync(OrganizeApp.As(method, path, user, tenant, permissions, content), Ct);
        Assert.True(response.StatusCode == expected, $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return response;
    }
}
