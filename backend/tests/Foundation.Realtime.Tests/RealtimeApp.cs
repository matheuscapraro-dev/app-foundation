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
using Npgsql;
using Foundation.Application;
using Foundation.Identity;
using Foundation.Persistence;
using Foundation.Realtime.AspNetCore;
using Foundation.Web;
using Testcontainers.PostgreSql;

namespace Foundation.Realtime.Tests;

/// <summary>A empresa do app de prova.</summary>
public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }
}

public sealed class RealtimeTestContext(DbContextOptions<RealtimeTestContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext)
{
    public DbSet<Company> Companies => Set<Company>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Company>().ToTable("companies");
        modelBuilder.AddFoundationRealtime<Company>();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>
/// Um app mínimo com o stream da plataforma num Postgres de verdade (Docker ou
/// <c>FOUNDATION_TEST_DATABASE</c>), um banco por classe de prova. A sessão vem dos cabeçalhos
/// <c>X-User</c>, <c>X-Tenant</c> e <c>X-Permission</c> (uma ou mais).
/// </summary>
public sealed class RealtimeApp : IAsyncLifetime
{
    public const string ManagePermission = "things.manage";

    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _database;
    private string? _unavailable;
    private WebApplication? _app;

    public HttpClient Client => Ready().GetTestClient();

    public IServiceProvider Services => Ready().Services;

    public async ValueTask InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("FOUNDATION_TEST_DATABASE") is { Length: > 0 } configured)
        {
            _server = configured;
        }
        else
        {
            try
            {
                _container = new PostgreSqlBuilder("postgres:17-alpine").Build();
                await _container.StartAsync();
                _server = _container.GetConnectionString();
            }
            catch (DotNet.Testcontainers.Builders.DockerUnavailableException exception)
            {
                _unavailable = exception.Message;
                return;
            }
        }

        _database = $"realtime_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
        var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = connectionString,
            ["Realtime:HeartbeatInterval"] = "00:00:00.300",
            ["Realtime:MaxConnectionsPerUser"] = "2",
            ["RateLimiting:GlobalPermitsPerMinute"] = "100000",
        });

        builder.Services.AddFoundationPersistence();
        builder.Services.AddDbContext<RealtimeTestContext>(options => options.UseFoundationNpgsql(connectionString));
        builder.Services.AddFoundationRealtime<RealtimeTestContext>();
        builder.Services.AddFoundationRealtimeFanOut();
        builder.Services.AddFoundationStreamEndpoint();
        builder.Services.AddFoundationWeb();
        builder.Services.AddAuthentication(HeaderAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.SchemeName, null);
        builder.Services.AddScoped<IUserContext, ClaimsUserContext>();
        builder.Services.AddSingleton<IPermissionEvaluator, ClaimPermissions>();

        _app = builder.Build();
        _app.UseFoundationWeb();
        _app.MapFoundationStream();
        _app.MapFoundationPresence();

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RealtimeTestContext>().Database.EnsureCreatedAsync();
        }

        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Uma empresa nova no banco.</summary>
    public async Task<Guid> NewCompanyAsync()
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RealtimeTestContext>();
        var company = new Company($"Empresa {Guid.NewGuid():N}");
        db.Companies.Add(company);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return company.Id;
    }

    /// <summary>Publica como um caso de uso publicaria: no escopo da empresa, na transação do contexto.</summary>
    public async Task PublishAsync(Guid tenantId, Func<IRealtimePublisher, Task> publish)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenantId);
        await publish(scope.ServiceProvider.GetRequiredService<IRealtimePublisher>());
    }

    public static HttpRequestMessage StreamRequest(Guid userId, Guid tenantId, string query = "", params string[] permissions)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/stream" + query);
        request.Headers.Add("X-User", userId.ToString());
        request.Headers.Add("X-Tenant", tenantId.ToString());
        foreach (var permission in permissions)
        {
            request.Headers.Add("X-Permission", permission);
        }

        return request;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        if (_database is not null)
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private WebApplication Ready()
    {
        if (_unavailable is not null)
        {
            Assert.Skip($"Sem Docker para o Postgres: {_unavailable}");
        }

        return _app!;
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_server) { Database = "postgres" }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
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

            claims.AddRange(Request.Headers["X-Permission"].Select(permission => new Claim("permission", permission!)));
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

    private sealed class ClaimPermissions : IPermissionEvaluator
    {
        public bool HasPermission(ClaimsPrincipal user, string permission) => user.HasClaim("permission", permission);
    }
}
