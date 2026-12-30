using System.Net;
using Foundation.Search.AspNetCore;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// A busca que todo app recebe da plataforma (<c>/api/v1/search</c>). O app novo não tem registro com
/// notas: a busca responde vazia, e tipo de conteúdo novo entra como fonte em Infrastructure/Search.
/// </summary>
public class SearchTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Whoever_uses_the_app_searches_and_an_empty_query_is_invalid()
    {
        using var browser = factory.CreateBrowser();
        await browser.RegisterAsync();

        var found = await (await browser.GetAsync("/api/v1/search?q=orcamento", Ct)).ReadAsync<SearchResponse>();
        var empty = await browser.GetAsync("/api/v1/search?q=%20", Ct);

        Assert.Empty(found.Items);
        await empty.ReadProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Without_a_session_the_search_answers_401()
    {
        using var browser = factory.CreateBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/search?q=orcamento", Ct)).StatusCode);
    }
}
