using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Foundation.Identity;
using Foundation.Identity.AspNetCore;
using Foundation.Identity.Testing;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>Corpo de erro da API (ProblemDetails + extensões da plataforma).</summary>
public sealed record ApiProblem(
    int Status,
    string? Detail,
    string? Code,
    string? TraceId,
    Dictionary<string, string[]>? Errors);

internal static class TestClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Cliente que guarda cookies, como um navegador. Cada chamada é um "navegador" novo.</summary>
    public static HttpClient CreateBrowser(this WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false,
        });

    public static string UniqueEmail() => $"pessoa-{Guid.NewGuid():N}@prova.test";

    /// <summary>Entra pelo provedor de identidade de mentira. Devolve o redirecionamento final da API para o front.</summary>
    public static Task<HttpResponseMessage> SignInAsync(this HttpClient browser, string email, string startQuery = "") =>
        ApiFactory.Oidc.SignInAsync(browser, FakeOidcProvider.Person(email), startQuery, cancellationToken: Ct);

    /// <summary>
    /// Cria uma empresa nova como fará uma pessoa nova: entra pelo provedor de identidade, volta para "falta o nome
    /// da empresa" e o informa. Deixa o cliente autenticado como dono.
    /// </summary>
    public static async Task<CurrentUserResponse> RegisterAsync(this HttpClient client, string? email = null, string companyName = "Empresa de Prova")
    {
        var callback = await client.SignInAsync(email ?? UniqueEmail(), "?intent=signup");
        Assert.Equal($"{ApiFactory.AllowedOrigin}/signup/finish", callback.Headers.Location!.AbsoluteUri);

        var response = await client.PostAsJsonAsync("/api/v1/auth/signup/external", new CompleteSignupRequest(companyName), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<CurrentUserResponse>();
    }

    public static async Task<CurrentUserResponse> MeAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<CurrentUserResponse>("/api/v1/auth/me", Json, Ct))!;

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(Json, Ct)
        ?? throw new InvalidOperationException("Resposta sem corpo.");

    /// <summary>Lê o erro e confere o que toda falha da API precisa ter: formato, código e traceId.</summary>
    public static async Task<ApiProblem> ReadProblemAsync(this HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.ReadAsync<ApiProblem>();
        Assert.Equal((int)expectedStatus, problem.Status);
        Assert.False(string.IsNullOrWhiteSpace(problem.Code));
        Assert.Matches("^[0-9a-f]{32}$", problem.TraceId);
        return problem;
    }

    /// <summary>
    /// Quantas consultas ao banco a requisição fez (o cabeçalho Server-Timing, ligado nas provas). Para pegar
    /// N+1: o número de uma lista não pode crescer com o tamanho dela.
    /// </summary>
    public static int DatabaseQueries(this HttpResponseMessage response)
    {
        var timing = Assert.Single(response.Headers.GetValues("Server-Timing"), value => value.StartsWith("db;", StringComparison.Ordinal));
        var count = System.Text.RegularExpressions.Regex.Match(timing, @"desc=""(\d+)""").Groups[1].Value;
        return int.Parse(count, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>O <c>sub</c> que o provedor de identidade de mentira dá a quem entra com o e-mail.</summary>
    public static string Subject(string email) => (string)FakeOidcProvider.Person(email)["sub"];
}
