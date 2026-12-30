using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Foundation.Identity.AspNetCore.Tests;

namespace Foundation.Mcp.Tests;

/// <summary>Uma ferramenta de prova: diz quem a plataforma entendeu que está pedindo.</summary>
[McpServerToolType]
public sealed class WhoAmITools(Identity.ISessionUser user, Application.ActorScope actors)
{
    [McpServerTool(Name = "actor"), Description("Quem a autoria do que for gravado vai dizer que fez.")]
    public string Actor() => actors.Current is { } actor ? $"{actor.Kind}|{actor.UserId}|{actor.Origin}" : "ninguém";

    [McpServerTool(Name = "whoami"), Description("Quem fez o pedido, em qual empresa e com qual papel.")]
    public string WhoAmI() => $"{user.UserId}|{user.TenantId}|{user.Role}";
}

/// <summary>Uma escrita de prova: cada chamada que chega soma um e devolve o total.</summary>
[McpServerToolType]
public sealed class CounterTools
{
    private static int _total;

    public static int Total => _total;

    [McpServerTool(Name = "counter_add"), Description("Soma um ao contador.")]
    public static string Add() => Interlocked.Increment(ref _total).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Uma leitura com saída estruturada e campos vazios, que o servidor manda sem os nulos.</summary>
[McpServerToolType]
public sealed class ProfileTools
{
    public sealed record Address(string City, string? Complement);

    public sealed record Profile(string Name, string? Phone, Address Home, IReadOnlyList<Address> Others);

    [McpServerTool(Name = "profile_get", UseStructuredContent = true), Description("Uma ficha com campos vazios.")]
    public static Profile Get() => new("Ana", null, new Address("Curitiba", null), [new Address("Joinville", null)]);
}

/// <summary>O app de prova da identidade web, com o <c>/mcp</c> ligado e o esquema escolhido pela rota.</summary>
public sealed class McpApp : WebIdentityApp
{
    public const string Audience = "app-de-prova-api";
    public const string Agent = "assistente-de-prova";
    public const string AppAgent = "agente-do-app";

    protected override string DefaultScheme => McpAuthenticationDefaults.RouteScheme;

    protected override void ConfigureServices(WebApplicationBuilder builder, AuthenticationBuilder authentication)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mcp:Enabled"] = "true",
            ["Mcp:Audiences:0"] = Audience,
            ["Mcp:AllowedClients:0"] = Agent,
        });
        authentication.AddFoundationMcpAuthentication(builder.Configuration);
        builder.Services.AddSingleton(new McpTrustedClient(AppAgent));
        builder.Services.AddFoundationMcp("prova", "App de prova", "Só para provas.").WithTools<WhoAmITools>(McpServer.JsonOptions).WithTools<CounterTools>(McpServer.JsonOptions).WithTools<ProfileTools>(McpServer.JsonOptions);
        builder.Services.PostConfigure<JwtBearerOptions>(McpAuthenticationDefaults.Scheme, options =>
        {
            options.Configuration = Oidc.Configuration;
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(Oidc.Configuration);
        });
    }

    protected override void Map(WebApplication app) => app.MapFoundationMcp();
}

/// <summary>
/// O <c>/mcp</c> só abre com um access token do provedor de identidade, para o app certo e o cliente aceito; a
/// pessoa do token vira a conta do app com a empresa e o papel do vínculo, como numa sessão.
/// </summary>
public sealed class McpTests(McpApp app) : IClassFixture<McpApp>
{
    private const string Initialize =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"prova","version":"1"}}}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_token_for_this_app_acts_as_the_person_in_their_company_with_their_role()
    {
        var subject = $"sub-{Guid.CreateVersion7():N}";
        var me = await app.SignUpDirectlyAsync(Person(subject), "Oficina do agente");

        await using var client = await ConnectAsync(app.Oidc.AccessToken(subject, McpApp.Audience, McpApp.Agent));
        var tools = await client.ListToolsAsync(cancellationToken: Ct);
        Assert.Contains(tools, tool => tool.Name == "whoami");

        var result = await client.CallToolAsync("whoami", cancellationToken: Ct);
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        Assert.Equal($"{me.Id}|{me.Tenant.Id}|{Identity.Role.Owner}", text);
    }

    [Theory]
    [InlineData(McpApp.Agent, "Assistente")]
    [InlineData(McpApp.AppAgent, "Assistente")]
    public async Task What_comes_through_mcp_is_an_agent_acting_for_the_person_of_the_token(string client, string origin)
    {
        var subject = $"sub-{Guid.CreateVersion7():N}";
        var me = await app.SignUpDirectlyAsync(Person(subject), "Oficina do autor");

        await using var mcp = await ConnectAsync(app.Oidc.AccessToken(subject, McpApp.Audience, client));
        var result = await mcp.CallToolAsync("actor", cancellationToken: Ct);

        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        Assert.Equal($"{Application.ActorKinds.Agent}|{me.Id}|{origin}", text);
    }

    [Fact]
    public async Task The_output_schema_does_not_require_the_empty_fields_the_server_leaves_out()
    {
        var subject = $"sub-{Guid.CreateVersion7():N}";
        await app.SignUpDirectlyAsync(Person(subject), "Oficina da ficha");
        await using var client = await ConnectAsync(app.Oidc.AccessToken(subject, McpApp.Audience, McpApp.Agent));

        var tool = (await client.ListToolsAsync(cancellationToken: Ct)).Single(tool => tool.Name == "profile_get");
        var result = await client.CallToolAsync("profile_get", cancellationToken: Ct);

        // O Claude Code confere a saída contra o esquema: obrigatório que não veio derrubava a ferramenta.
        var schema = tool.ProtocolTool.OutputSchema!.Value;
        var output = result.StructuredContent!.Value;
        AssertRequiredPresent(schema, output);
        Assert.False(output.TryGetProperty("phone", out _));
        Assert.Contains("name", Required(schema));
        Assert.DoesNotContain("phone", Required(schema));
    }

    private static string[] Required(JsonElement schema) =>
        schema.TryGetProperty("required", out var required) ? required.EnumerateArray().Select(item => item.GetString()!).ToArray() : [];

    private static void AssertRequiredPresent(JsonElement schema, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties))
        {
            foreach (var name in Required(schema))
            {
                Assert.True(value.TryGetProperty(name, out _), $"'{name}' é obrigatório no esquema e não veio na saída.");
            }

            foreach (var property in value.EnumerateObject())
            {
                if (properties.TryGetProperty(property.Name, out var definition))
                {
                    AssertRequiredPresent(definition, property.Value);
                }
            }
        }
        else if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            foreach (var item in value.EnumerateArray())
            {
                AssertRequiredPresent(items, item);
            }
        }
    }

    [Fact]
    public async Task The_same_idempotency_key_writes_once_and_returns_the_same_result_but_only_to_whoever_sent_it()
    {
        var subject = $"sub-{Guid.CreateVersion7():N}";
        await app.SignUpDirectlyAsync(Person(subject), "Oficina da chave");
        var other = $"sub-{Guid.CreateVersion7():N}";
        await app.SignUpDirectlyAsync(Person(other), "Outra oficina");
        var key = $"aprovacao-{Guid.CreateVersion7():N}";
        var before = CounterTools.Total;

        var first = await AddAsync(subject, key);
        var again = await AddAsync(subject, key);
        var otherPerson = await AddAsync(other, key);
        var newKey = await AddAsync(subject, key + "-2");
        var noKey = await AddAsync(subject, key: null);

        Assert.Equal(first, again);
        Assert.NotEqual(first, otherPerson);
        Assert.NotEqual(otherPerson, newKey);
        Assert.Equal(before + 4, CounterTools.Total);
        Assert.Equal(before + 4, int.Parse(noKey, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Without_a_token_the_client_is_told_where_to_get_one()
    {
        using var http = app.Browser();

        var response = await PostInitializeAsync(http, token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("resource_metadata=\"http://localhost/.well-known/oauth-protected-resource/mcp\"", response.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
        var metadata = await http.GetStringAsync(McpServer.ResourceMetadataPath, Ct);
        Assert.Contains(FakeOidcProvider.Issuer, metadata, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("outra-audiencia", McpApp.Agent, false)]
    [InlineData(McpApp.Audience, "outro-cliente", false)]
    [InlineData(McpApp.Audience, McpApp.Agent, true)]
    public async Task A_token_for_another_app_or_client_or_signed_by_someone_else_is_refused(string audience, string clientId, bool wrongKey)
    {
        var subject = $"sub-{Guid.CreateVersion7():N}";
        await app.SignUpDirectlyAsync(Person(subject), "Recusas");
        using var http = app.Browser();

        var response = await PostInitializeAsync(http, app.Oidc.AccessToken(subject, audience, clientId, wrongKey));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_client_the_app_trusts_in_code_enters_without_being_in_the_configured_list()
    {
        var subject = $"sub-{Guid.CreateVersion7():N}";
        await app.SignUpDirectlyAsync(Person(subject), "Oficina do agente do app");

        await using var client = await ConnectAsync(app.Oidc.AccessToken(subject, McpApp.Audience, McpApp.AppAgent));

        Assert.Contains(await client.ListToolsAsync(cancellationToken: Ct), tool => tool.Name == "whoami");
    }

    [Fact]
    public async Task A_person_without_a_company_here_is_refused_with_the_reason()
    {
        using var http = app.Browser();

        var response = await PostInitializeAsync(http, app.Oidc.AccessToken($"sub-{Guid.CreateVersion7():N}", McpApp.Audience, McpApp.Agent));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(Identity.AuthErrors.NoMembership.Code, await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_session_cookie_does_not_open_the_mcp()
    {
        using var http = app.Browser();
        http.DefaultRequestHeaders.Add("Cookie", "app_session=qualquer");

        var response = await PostInitializeAsync(http, token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static Identity.ExternalIdentityInfo Person(string subject) =>
        new(WebIdentityApp.Provider, subject, $"{subject}@exemplo.test", EmailVerified: true, "Agente");

    private async Task<string> AddAsync(string subject, string? key)
    {
        await using var client = await ConnectAsync(app.Oidc.AccessToken(subject, McpApp.Audience, McpApp.Agent), key);
        var result = await client.CallToolAsync("counter_add", cancellationToken: Ct);
        return string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    private async Task<McpClient> ConnectAsync(string token, string? idempotencyKey = null)
    {
        var headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" };
        if (idempotencyKey is not null)
        {
            headers["Idempotency-Key"] = idempotencyKey;
        }

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri("http://localhost/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = headers,
            },
            app.Browser(),
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: Ct);
    }

    private static Task<HttpResponseMessage> PostInitializeAsync(HttpClient http, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(Initialize, Encoding.UTF8, "application/json"),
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
