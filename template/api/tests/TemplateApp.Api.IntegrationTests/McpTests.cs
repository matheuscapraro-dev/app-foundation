using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using Foundation.Identity.Testing;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>A entrada <c>/mcp</c> para agentes: token do provedor de identidade, a empresa e o papel de quem pediu.</summary>
public class McpTests(ApiFactory factory)
{
    private const string InitializeRequest =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"prova","version":"1.0"}}}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_agent_with_the_persons_token_lists_the_team_of_the_persons_company()
    {
        using var owner = factory.CreateBrowser();
        var email = TestClient.UniqueEmail();
        var me = await owner.RegisterAsync(email, "Fábrica do Agente");

        await using var client = await ConnectAsync(ApiFactory.Oidc.AccessToken(TestClient.Subject(email), ApiFactory.McpAudience));
        var tools = await client.ListToolsAsync(cancellationToken: Ct);
        var result = await client.CallToolAsync("team_list", new Dictionary<string, object?>(), cancellationToken: Ct);

        // O app ainda não tem ação: tudo só lê.
        Assert.All(
            tools,
            tool => Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint));
        Assert.NotEqual(true, result.IsError);
        var names = result.StructuredContent!.Value.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("name").GetString())
            .ToList();
        Assert.Equal([me.Name], names);

        // A auditoria, pela ferramenta da plataforma e com a permissão da pessoa.
        var audit = await client.CallToolAsync("audit_summary", new Dictionary<string, object?>(), cancellationToken: Ct);
        Assert.NotEqual(true, audit.IsError);
    }

    [Fact]
    public async Task Without_a_token_it_answers_401_pointing_to_the_resource_metadata()
    {
        using var http = factory.CreateClient();

        var response = await PostInitializeAsync(http, token: null);
        var metadata = await http.GetFromJsonAsync<JsonElement>("/.well-known/oauth-protected-resource/mcp", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("resource_metadata=", response.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
        Assert.Equal(FakeOidcProvider.Issuer, metadata.GetProperty("authorization_servers")[0].GetString());
    }

    [Fact]
    public async Task A_token_for_another_app_is_refused()
    {
        using var http = factory.CreateClient();

        var response = await PostInitializeAsync(http, ApiFactory.Oidc.AccessToken("alguem", "outro-app"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<McpClient> ConnectAsync(string token)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(factory.Server.BaseAddress, "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" },
            },
            factory.CreateClient(),
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: Ct);
    }

    private static Task<HttpResponseMessage> PostInitializeAsync(HttpClient http, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(InitializeRequest, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return http.SendAsync(request, Ct);
    }
}
