using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Web.Tests;

/// <summary>O pipeline inteiro, pela API de prova: o que todo app recebe ao usar a camada web.</summary>
public sealed class WebTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task A_framework_error_comes_as_problem_details_with_code_trace_and_security_headers()
    {
        await using var api = await TestApi.StartAsync();

        var response = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/nada", Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await ProblemAsync(response);
        Assert.Equal(HttpErrorCodes.NotFound, problem.GetProperty("code").GetString());
        Assert.Matches("^[0-9a-f]{32}$", problem.GetProperty("traceId").GetString());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task An_endpoint_without_authorization_requires_login()
    {
        await using var api = await TestApi.StartAsync();

        var anonymous = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/scope"), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/public"), Ct)).StatusCode);
    }

    [Fact]
    public async Task The_session_company_scopes_the_request_except_on_account_endpoints()
    {
        await using var api = await TestApi.StartAsync();
        var tenant = Guid.NewGuid();

        var scoped = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/scope", Guid.NewGuid(), tenant), Ct);
        Assert.Equal(tenant, (await scoped.Content.ReadFromJsonAsync<TestApi.ScopeResponse>(Ct))!.TenantId);
        Assert.Matches("^[0-9a-f]{32}$", scoped.Headers.GetValues(RequestContextMiddleware.TraceIdHeader).Single());

        var agnostic = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/account/scope", Guid.NewGuid(), tenant), Ct);
        Assert.Null((await agnostic.Content.ReadFromJsonAsync<TestApi.ScopeResponse>(Ct))!.TenantId);
    }

    [Fact]
    public async Task A_permission_is_granted_only_by_the_app_evaluator()
    {
        await using var api = await TestApi.StartAsync();

        var manager = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/orders", Guid.NewGuid(), Guid.NewGuid(), "manager"), Ct);
        Assert.Equal(HttpStatusCode.OK, manager.StatusCode);

        var seller = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/orders", Guid.NewGuid(), Guid.NewGuid(), "seller"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, seller.StatusCode);
    }

    [Fact]
    public async Task Without_an_app_evaluator_no_permission_is_granted()
    {
        await using var api = await TestApi.StartAsync(appPermissions: false);

        var response = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/orders", Guid.NewGuid(), Guid.NewGuid(), "manager"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_write_from_another_site_is_refused_and_from_the_front_is_accepted()
    {
        await using var api = await TestApi.StartAsync();

        var hostile = TestApi.Request(HttpMethod.Post, "/public");
        hostile.Headers.Add("Origin", "https://malicioso.test");
        var refused = await api.Client.SendAsync(hostile, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpErrorCodes.CrossSiteRequest, (await ProblemAsync(refused)).GetProperty("code").GetString());

        var crossSite = TestApi.Request(HttpMethod.Post, "/public");
        crossSite.Headers.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.SendAsync(crossSite, Ct)).StatusCode);

        var front = TestApi.Request(HttpMethod.Post, "/public");
        front.Headers.Add("Origin", TestApi.AllowedOrigin);
        Assert.Equal(HttpStatusCode.OK, (await api.Client.SendAsync(front, Ct)).StatusCode);
    }

    [Fact]
    public async Task Only_the_front_origin_passes_cors_with_credentials()
    {
        await using var api = await TestApi.StartAsync();

        var preflight = new HttpRequestMessage(HttpMethod.Options, "/public");
        preflight.Headers.Add("Origin", TestApi.AllowedOrigin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        var allowed = await api.Client.SendAsync(preflight, Ct);
        Assert.Equal(TestApi.AllowedOrigin, allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", allowed.Headers.GetValues("Access-Control-Allow-Credentials").Single());

        var foreign = new HttpRequestMessage(HttpMethod.Options, "/public");
        foreign.Headers.Add("Origin", "https://malicioso.test");
        foreign.Headers.Add("Access-Control-Request-Method", "POST");
        Assert.False((await api.Client.SendAsync(foreign, Ct)).Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task The_login_limit_answers_429_with_retry_after()
    {
        await using var api = await TestApi.StartAsync();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, (await api.Client.SendAsync(TestApi.Request(HttpMethod.Post, "/login"), Ct)).StatusCode);
        }

        var limited = await api.Client.SendAsync(TestApi.Request(HttpMethod.Post, "/login"), Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpErrorCodes.RateLimited, (await ProblemAsync(limited)).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("ok", HttpStatusCode.OK, null)]
    [InlineData("missing", HttpStatusCode.NotFound, "order.not_found")]
    [InlineData("invalid", HttpStatusCode.BadRequest, "validation.failed")]
    [InlineData("empty", HttpStatusCode.NoContent, null)]
    public async Task A_result_becomes_the_matching_response(string kind, HttpStatusCode status, string? code)
    {
        await using var api = await TestApi.StartAsync();

        var response = await api.Client.GetAsync($"/results/{kind}", Ct);

        Assert.Equal(status, response.StatusCode);
        if (code is null)
        {
            return;
        }

        var problem = await ProblemAsync(response);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.True(problem.TryGetProperty("traceId", out _));
        if (kind == "invalid")
        {
            Assert.Equal("Informe a quantidade.", problem.GetProperty("errors").GetProperty("quantity")[0].GetString());
        }
    }

    [Fact]
    public async Task An_unknown_exception_is_a_500_that_hides_the_details()
    {
        await using var api = await TestApi.StartAsync();

        var response = await api.Client.GetAsync("/throw/other", Ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("segredo interno", body, StringComparison.Ordinal);
        Assert.Contains(HttpErrorCodes.Unexpected, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Known_exceptions_become_answers_the_person_can_act_on()
    {
        await using var api = await TestApi.StartAsync(services =>
            services.AddSingleton<IExceptionProblemMapper, TimeoutMapper>());

        var concurrent = await api.Client.GetAsync("/throw/concurrent", Ct);
        Assert.Equal(HttpStatusCode.Conflict, concurrent.StatusCode);
        Assert.Equal(HttpErrorCodes.ConcurrentUpdate, (await ProblemAsync(concurrent)).GetProperty("code").GetString());

        var custom = await api.Client.GetAsync("/throw/custom", Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, custom.StatusCode);
        Assert.Equal("provider.timeout", (await ProblemAsync(custom)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Json_is_strict_and_unreadable_bodies_are_malformed_requests()
    {
        await using var api = await TestApi.StartAsync();

        var ok = await api.Client.PostAsync("/orders", Json("""{"quantity":25}"""), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        var quoted = await api.Client.PostAsync("/orders", Json("""{"quantity":"25"}"""), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, quoted.StatusCode);
        Assert.Equal(HttpErrorCodes.MalformedRequest, (await ProblemAsync(quoted)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Health_routes_are_open()
    {
        await using var api = await TestApi.StartAsync();

        foreach (var path in new[] { "/health/live", "/health/ready", "/health/dependencies" })
        {
            Assert.Equal(HttpStatusCode.OK, (await api.Client.GetAsync(path, Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task The_contract_names_nested_types_flat_and_keeps_long_as_a_plain_number()
    {
        await using var api = await TestApi.StartAsync();

        var document = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

        Assert.Equal("API de prova", document.GetProperty("info").GetProperty("title").GetString());
        var schemas = document.GetProperty("components").GetProperty("schemas");
        Assert.True(schemas.TryGetProperty("OrderCommand", out _));
        var position = schemas.GetProperty("OrderResponse").GetProperty("properties").GetProperty("position");
        Assert.False(position.TryGetProperty("format", out _));
    }

    [Fact]
    public async Task A_company_has_its_own_limit_on_top_of_each_persons()
    {
        await using var api = await TestApi.StartAsync(settings: new Dictionary<string, string?>
        {
            ["RateLimiting:GlobalPermitsPerMinute"] = "100",
            ["RateLimiting:TenantPermitsPerMinute"] = "3",
        });
        var (busy, other) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        // Três pessoas diferentes da mesma empresa gastam a cota dela; a quarta já é recusada.
        for (var person = 0; person < 3; person++)
        {
            var allowed = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/scope", Guid.CreateVersion7(), busy), Ct);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var limited = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/scope", Guid.CreateVersion7(), busy), Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpErrorCodes.RateLimited, (await ProblemAsync(limited)).GetProperty("code").GetString());

        // As outras empresas e quem não está logado seguem com a cota delas.
        var elsewhere = await api.Client.SendAsync(TestApi.Request(HttpMethod.Get, "/scope", Guid.CreateVersion7(), other), Ct);
        Assert.Equal(HttpStatusCode.OK, elsewhere.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.Client.GetAsync("/public", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_database_query_count_goes_to_server_timing_only_when_enabled()
    {
        await using (var api = await TestApi.StartAsync(settings: new Dictionary<string, string?> { ["DatabaseQueries:ServerTiming"] = "true" }))
        {
            var response = await api.Client.GetAsync("/public", Ct);
            Assert.Matches("^db;desc=\"0\";dur=0$", Assert.Single(response.Headers.GetValues("Server-Timing")));
        }

        await using (var api = await TestApi.StartAsync())
        {
            Assert.False((await api.Client.GetAsync("/public", Ct)).Headers.Contains("Server-Timing"));
        }
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private sealed class TimeoutMapper : IExceptionProblemMapper
    {
        public ExceptionProblem? Map(Exception exception) => exception is TimeoutException
            ? new ExceptionProblem(StatusCodes.Status503ServiceUnavailable, "provider.timeout", "O provedor não respondeu.")
            : null;
    }
}
