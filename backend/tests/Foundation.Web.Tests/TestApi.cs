using System.Diagnostics;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Persistence;

namespace Foundation.Web.Tests;

/// <summary>
/// Uma API mínima montada como um app monta a dele (<c>AddFoundationWeb</c> + <c>UseFoundationWeb</c>), com
/// uma autenticação de prova: os cabeçalhos <c>X-User</c>, <c>X-Tenant</c> e <c>X-Role</c> viram a sessão.
/// </summary>
public sealed class TestApi : IAsyncDisposable
{
    public const string AllowedOrigin = "https://app.exemplo.test";

    /// <summary>Faz o papel do OpenTelemetry do app: com alguém ouvindo, toda requisição tem trace.</summary>
    private static readonly ActivityListener Tracing = StartTracing();

    private readonly WebApplication _app;

    private TestApi(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    public HttpClient Client { get; }

    public static async Task<TestApi> StartAsync(
        Action<IServiceCollection>? services = null,
        bool appPermissions = true,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        GC.KeepAlive(Tracing);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Security:AllowedOrigins:0"] = AllowedOrigin + "/",
            ["RateLimiting:AuthPermitsPerMinute"] = "2",
        });
        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        if (appPermissions)
        {
            builder.Services.AddSingleton<IPermissionEvaluator, RolePermissions>();
        }

        builder.Services.AddFoundationWeb();
        builder.Services.AddFoundationOpenApi("API de prova", "Contrato das provas.");
        builder.Services.AddAuthentication(HeaderAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.SchemeName, null);
        builder.Services.AddScoped<IUserContext, ClaimsUserContext>();
        builder.Services.AddScoped<TenantContext>();
        builder.Services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());
        builder.Services.AddHealthChecks();
        services?.Invoke(builder.Services);

        var app = builder.Build();
        app.UseFoundationWeb();
        app.MapFoundationHealthChecks();
        app.MapOpenApi().AllowAnonymous();
        MapDefaultEndpoints(app);

        await app.StartAsync(TestContext.Current.CancellationToken);
        return new TestApi(app);
    }

    public static HttpRequestMessage Request(HttpMethod method, string path, Guid? user = null, Guid? tenant = null, string? role = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (user is { } userId)
        {
            request.Headers.Add("X-User", userId.ToString());
        }

        if (tenant is { } tenantId)
        {
            request.Headers.Add("X-Tenant", tenantId.ToString());
        }

        if (role is not null)
        {
            request.Headers.Add("X-Role", role);
        }

        return request;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private static ActivityListener StartTracing()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static void MapDefaultEndpoints(WebApplication app)
    {
        app.MapGet("/scope", (ITenantContext tenant) => new ScopeResponse(tenant.TenantId));
        app.MapGet("/account/scope", (ITenantContext tenant) => new ScopeResponse(tenant.TenantId)).TenantAgnostic();
        app.MapGet("/public", () => "ok").AllowAnonymous();
        app.MapPost("/public", () => "ok").AllowAnonymous();
        app.MapPost("/login", () => "ok").AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth);
        app.MapGet("/orders", () => "ok").RequirePermission(RolePermissions.ReadOrders);
        app.MapPost("/orders", (Order.Command command) => new Order.Response(command.Quantity, long.MaxValue / 1024)).AllowAnonymous();
        app.MapGet("/results/{kind}", (string kind) => kind switch
        {
            "ok" => Result<int>.Success(7).ToOk(),
            "missing" => Result<int>.Failure(Error.NotFound("order.not_found", "Pedido não encontrado.")).ToOk(),
            "invalid" => Result<int>.Failure(Error.Validation(new Dictionary<string, string[]> { ["quantity"] = ["Informe a quantidade."] })).ToOk(),
            _ => Result.Success().ToNoContent(),
        }).AllowAnonymous();
        app.MapGet("/throw/{kind}", IResult (string kind) => throw (kind switch
        {
            "concurrent" => new DbUpdateConcurrencyException("linha alterada"),
            "custom" => new TimeoutException("o provedor demorou"),
            _ => (Exception)new InvalidOperationException("segredo interno"),
        })).AllowAnonymous();
    }

    public sealed record ScopeResponse(Guid? TenantId);

    public static class Order
    {
        public sealed record Command(int Quantity);

        public sealed record Response(int Quantity, long Position);
    }

    private sealed class HeaderAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "header";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-User", out var user))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            List<Claim> claims = [new("sub", user.ToString())];
            if (Request.Headers.TryGetValue("X-Tenant", out var tenant))
            {
                claims.Add(new Claim("tenant_id", tenant.ToString()));
            }

            if (Request.Headers.TryGetValue("X-Role", out var role))
            {
                claims.Add(new Claim("role", role.ToString()));
            }

            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName, "sub", "role"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }

    private sealed class ClaimsUserContext(IHttpContextAccessor accessor) : IUserContext
    {
        private ClaimsPrincipal? User => accessor.HttpContext?.User;

        public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

        public Guid? UserId => Guid.TryParse(User?.FindFirstValue("sub"), out var id) ? id : null;

        public Guid? TenantId => Guid.TryParse(User?.FindFirstValue("tenant_id"), out var id) ? id : null;
    }

    private sealed class RolePermissions : IPermissionEvaluator
    {
        public const string ReadOrders = "orders.read";

        public bool HasPermission(ClaimsPrincipal user, string permission) =>
            permission == ReadOrders && user.FindFirstValue("role") is "manager";
    }
}
