using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Search.AspNetCore;

namespace Foundation.Search.Tests;

/// <summary>
/// A busca de ponta a ponta: o índice acompanha o que muda, acha sem acento e pelo radical, nunca devolve
/// o que é de outra empresa nem o que a pessoa não pode ver, e a manutenção acerta o que os eventos não
/// cobrem. Com pgvector no banco, prova também o significado.
/// </summary>
public sealed class SearchTests(SearchApp app) : IClassFixture<SearchApp>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Finds_without_accents_and_by_the_stem_and_never_from_another_company()
    {
        var (tenant, folder) = await app.NewCompanyAsync("Gráfica Ponto");
        var memo = await app.WriteAsync(tenant, folder, "Cliente pediu orçamento para cinquenta licenças do plano anual.");
        var (other, otherFolder) = await app.NewCompanyAsync("Outra");
        await app.WriteAsync(other, otherFolder, "Orçamento de licenças enviado ao cliente da outra empresa.");

        var hits = await SearchAsync("orcamento licenca", Guid.NewGuid(), tenant);

        var hit = Assert.Single(hits);
        Assert.Equal("memo", hit.Kind);
        Assert.Equal(memo, hit.SourceId);
        Assert.Equal("Memorando da pasta Gráfica Ponto", hit.Title);
        Assert.Equal($"/folders/{folder}?memo={memo}", hit.Path);
        Assert.Equal([$"tests/folder/{folder}"], hit.Links);
    }

    [Fact]
    public async Task A_record_that_changes_or_disappears_changes_the_index()
    {
        var (tenant, folder) = await app.NewCompanyAsync();
        var memo = await app.WriteAsync(tenant, folder, "Combinamos uma visita técnica na fábrica.");
        Assert.Single(await SearchAsync("visita tecnica", Guid.NewGuid(), tenant));

        await app.InTenantAsync(tenant, async services =>
        {
            var db = services.GetRequiredService<SearchTestContext>();
            await db.Memos.Where(candidate => candidate.Id == memo).ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.Text, "Combinamos uma demonstração online."), Ct);
            await services.GetRequiredService<SearchIndex>().RefreshAsync("memo", memo, Ct);
            return 0;
        });
        Assert.Empty(await SearchAsync("visita tecnica", Guid.NewGuid(), tenant));
        Assert.Single(await SearchAsync("demonstracao", Guid.NewGuid(), tenant));

        await app.InTenantAsync(tenant, async services =>
        {
            await services.GetRequiredService<SearchTestContext>().Memos.Where(candidate => candidate.Id == memo).ExecuteDeleteAsync(Ct);
            await services.GetRequiredService<SearchIndex>().RefreshAsync("memo", memo, Ct);
            return 0;
        });
        Assert.Empty(await SearchAsync("demonstracao", Guid.NewGuid(), tenant));
    }

    [Fact]
    public async Task A_renamed_record_refreshes_the_chunks_linked_to_it()
    {
        var (tenant, folder) = await app.NewCompanyAsync("Antiga");
        await app.WriteAsync(tenant, folder, "Reunião de alinhamento com a diretoria.");

        var refreshed = await app.InTenantAsync(tenant, async services =>
        {
            var db = services.GetRequiredService<SearchTestContext>();
            await db.Folders.Where(candidate => candidate.Id == folder).ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.Name, "Nova"), Ct);
            return await services.GetRequiredService<SearchIndex>().RefreshLinkedAsync($"tests/folder/{folder}", Ct);
        });

        Assert.Equal(1, refreshed);
        Assert.Equal("Memorando da pasta Nova", Assert.Single(await SearchAsync("alinhamento diretoria", Guid.NewGuid(), tenant)).Title);
    }

    [Fact]
    public async Task What_the_person_cannot_see_never_enters_the_ranking()
    {
        var (tenant, folder) = await app.NewCompanyAsync();
        var ana = Guid.NewGuid();
        var open = await app.WriteAsync(tenant, folder, "A entrega atrasou de novo hoje.");
        var secret = await app.WriteAsync(tenant, folder, "Entrega atrasada vai gerar multa contratual.", secret: true);
        var mine = await app.WriteAsync(tenant, folder, "Minha anotação: entrega atrasada pela transportadora.", privateTo: ana);

        var withoutPermission = await SearchAsync("entrega atrasada", ana, tenant);
        var withPermission = await SearchAsync("entrega atrasada", ana, tenant, TestPermissions.Secrets);
        var someoneElse = await SearchAsync("entrega atrasada", Guid.NewGuid(), tenant, TestPermissions.Secrets);
        var onlySecrets = await SearchAsync("entrega atrasada&kind=secret", ana, tenant, TestPermissions.Secrets);

        Assert.Equal([open, mine], withoutPermission.Select(hit => hit.SourceId).Order());
        Assert.Equal([open, secret, mine], withPermission.Select(hit => hit.SourceId).Order());
        Assert.DoesNotContain(someoneElse, hit => hit.SourceId == mine);
        Assert.Equal([secret], onlySecrets.Select(hit => hit.SourceId));
        using var forbidden = await app.Client.SendAsync(SearchApp.As("/search?q=entrega&kind=secret", ana, tenant), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Theory]
    [InlineData("/search?q=%20")]
    [InlineData("/search?q=entrega&limit=0")]
    [InlineData("/search?q=entrega&limit=26")]
    public async Task An_empty_query_or_a_limit_out_of_range_is_invalid(string path)
    {
        var (tenant, _) = await app.NewCompanyAsync();

        using var response = await app.Client.SendAsync(SearchApp.As(path, Guid.NewGuid(), tenant), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Maintenance_indexes_what_existed_and_removes_what_disappeared_without_an_event()
    {
        var (tenant, folder) = await app.NewCompanyAsync();
        var before = await app.WriteAsync(tenant, folder, "Inventário do almoxarifado feito em janeiro.", index: false);
        var maintenance = app.Services.GetRequiredService<SearchMaintenance>();

        Assert.True(await maintenance.BackfillAsync(Ct) >= 1);
        Assert.Equal(before, Assert.Single(await SearchAsync("inventario almoxarifado", Guid.NewGuid(), tenant)).SourceId);
        Assert.Equal(0, await maintenance.BackfillAsync(Ct));

        await app.InTenantAsync(tenant, services => services.GetRequiredService<SearchTestContext>().Memos.Where(memo => memo.Id == before).ExecuteDeleteAsync(Ct));
        Assert.True(await maintenance.CleanupAsync(Ct) >= 1);
        Assert.Empty(await SearchAsync("inventario almoxarifado", Guid.NewGuid(), tenant));
    }

    [Fact]
    public async Task Meaning_finds_what_shares_no_word_when_the_database_has_pgvector()
    {
        await using (var check = app.Services.CreateAsyncScope())
        {
            Assert.SkipUnless(
                await check.ServiceProvider.GetRequiredService<SearchSchema>().IsVectorAvailableAsync(Ct),
                "O Postgres destas provas não tem pgvector (FOUNDATION_TEST_POSTGRES_IMAGE com uma imagem que tenha).");
        }

        var (tenant, folder) = await app.NewCompanyAsync();
        await app.WriteAsync(tenant, folder, "A fatura de setembro ficou em aberto.");
        await app.Services.GetRequiredService<SearchMaintenance>().EmbedPendingAsync(Ct);

        var hit = Assert.Single(await SearchAsync("cobrança do boleto", Guid.NewGuid(), tenant));
        Assert.Contains("fatura", hit.Snippet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Long_text_with_emoji_comes_back_as_a_snippet_around_the_match()
    {
        var (tenant, folder) = await app.NewCompanyAsync();
        var opening = string.Concat(Enumerable.Repeat("Conversa boa com o dono 😀👍, falamos de várias coisas. ", 8));
        await app.WriteAsync(tenant, folder, opening + "No fim pediu orçamento da máquina nova 🙏 para março.");

        var snippet = Assert.Single(await SearchAsync("orçamento máquina", Guid.NewGuid(), tenant)).Snippet;

        Assert.StartsWith("…", snippet, StringComparison.Ordinal);
        Assert.Contains("orçamento da máquina", snippet, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ação 😀 já", "acao 😀 ja")]
    [InlineData("👍🏽OK", "👍🏽ok")]
    public void Folding_keeps_the_length_and_leaves_emoji_alone(string text, string expected)
    {
        var folded = SearchTerms.Fold(text);

        Assert.Equal(expected, folded);
        Assert.Equal(text.Length, folded.Length);
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(6, 960)]
    [InlineData(7, 1800)]
    [InlineData(500, 1800)]
    public void A_failing_embeddings_api_is_retried_less_and_less_often(int failures, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), SearchMaintenance.RetryDelay(failures, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void A_failing_embeddings_call_is_summarized_with_a_code_that_says_why()
    {
        Assert.Equal("embeddings.unauthorized", SearchMaintenance.EmbeddingErrorCode(new HttpRequestException("401", null, HttpStatusCode.Unauthorized)));
        Assert.Equal("embeddings.rate_limited", SearchMaintenance.EmbeddingErrorCode(new HttpRequestException("429", null, HttpStatusCode.TooManyRequests)));
        Assert.Equal("embeddings.unavailable", SearchMaintenance.EmbeddingErrorCode(new HttpRequestException("503", null, HttpStatusCode.ServiceUnavailable)));
        Assert.Equal("embeddings.timeout", SearchMaintenance.EmbeddingErrorCode(new TaskCanceledException()));
        Assert.Equal("embeddings.failed", SearchMaintenance.EmbeddingErrorCode(new InvalidOperationException()));
    }

    private async Task<IReadOnlyList<SearchHit>> SearchAsync(string query, Guid user, Guid tenant, string permissions = "")
    {
        using var response = await app.Client.SendAsync(SearchApp.As($"/search?q={query}", user, tenant, permissions), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SearchResponse>(Json, Ct))!.Items;
    }
}
