using System.Collections.Frozen;
using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Npgsql;
using Foundation.Application;
using Foundation.Application.Behaviors;
using Foundation.Persistence;
using Foundation.Web;
using Testcontainers.PostgreSql;

namespace Foundation.Identity.AspNetCore.Tests;

public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }
}

public sealed class WebTestContext(DbContextOptions<WebTestContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), IIdentityDbContext
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    IQueryable<TenantBase> IIdentityDbContext.Tenants => Companies;

    protected override Type? TenantEntityType => typeof(Company);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddFoundationIdentity<Company>();
        modelBuilder.AddDomainEventOutbox();
        base.OnModelCreating(modelBuilder);
    }
}

public sealed class RolePermissions : IRolePermissions
{
    public const string OrdersRead = "orders:read";

    public IReadOnlySet<string> For(Role role) => role switch
    {
        Role.Owner or Role.Admin => FrozenSet.ToFrozenSet([OrdersRead, IdentityPermissions.ManageMembers]),
        _ => FrozenSet.ToFrozenSet([OrdersRead]),
    };
}

public sealed class CompanyProvisioner(WebTestContext db) : ITenantProvisioner
{
    public TenantBase Provision(string name)
    {
        var company = new Company(name);
        db.Companies.Add(company);
        return company;
    }
}

public sealed class NoMailer : IInvitationMailer
{
    public Task SendAsync(InvitationEmail invitation, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Um app mínimo com a identidade web da plataforma, como um app monta a dele, contra o provedor de identidade
/// de mentira (<see cref="FakeOidcProvider"/>) e um Postgres de verdade (Docker ou
/// <c>FOUNDATION_TEST_DATABASE</c>).
/// </summary>
public class WebIdentityApp : IAsyncLifetime
{
    public const string Provider = "foundation";
    public const string Front = "https://app.exemplo.test";

    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _database;
    private string? _unavailable;
    private WebApplication? _app;

    public FakeOidcProvider Oidc { get; } = new();

    public virtual async ValueTask InitializeAsync()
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

        _database = $"identity_web_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
        var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = Front,
            ["Security:AllowedOrigins:0"] = Front,
            ["Auth:AllowSelfSignup"] = "true",
            // Cada prova começa logins; o limite de login de verdade (por IP) derrubaria a suíte.
            ["RateLimiting:AuthPermitsPerMinute"] = "10000",
            ["Auth:Session:CookieName"] = "app_session",
            ["Auth:Session:SecureCookie"] = "false",
            ["Auth:Providers:foundation:Authority"] = FakeOidcProvider.Issuer,
            ["Auth:Providers:foundation:ClientId"] = FakeOidcProvider.ClientId,
            ["Auth:Providers:foundation:ClientSecret"] = FakeOidcProvider.ClientSecret,
        });

        var services = builder.Services;
        services.AddFoundationPersistence();
        services.AddDomainEventOutbox(typeof(User).Assembly);
        services.AddDbContext<WebTestContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddScoped<IIdentityDbContext>(provider => provider.GetRequiredService<WebTestContext>());
        services.AddSingleton<IRolePermissions, RolePermissions>();
        services.AddScoped<ITenantProvisioner, CompanyProvisioner>();
        services.AddSingleton<IInvitationMailer, NoMailer>();
        services.AddSingleton<IEcosystemApps, EchoEcosystemApps>();
        services.AddFoundationIdentity();
        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.Assemblies = [typeof(IdentityDependencyInjection)];
            options.PipelineBehaviors = [typeof(ValidationBehavior<,>)];
        });
        services.AddFoundationWeb();
        ConfigureServices(builder, services.AddAuthentication(DefaultScheme).AddFoundationIdentityWeb(builder.Configuration));
        services.PostConfigure<OpenIdConnectOptions>(Provider, options =>
        {
            options.Configuration = Oidc.Configuration;
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(Oidc.Configuration);
            options.Backchannel = new HttpClient(Oidc);
        });

        _app = builder.Build();
        _app.UseFoundationWeb();
        var api = _app.MapGroup("/api/v1");
        api.MapFoundationIdentityEndpoints(options => options.TeamPermission = RolePermissions.OrdersRead);
        api.MapGet("/orders", () => "ok").RequirePermission(RolePermissions.OrdersRead);
        Map(_app);

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<WebTestContext>().Database.EnsureCreatedAsync();
        }

        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Um navegador: guarda os cookies e não segue redirecionamentos (a prova olha cada um).</summary>
    public HttpClient Browser()
    {
        if (_unavailable is not null)
        {
            Assert.Skip($"Sem Docker para o Postgres: {_unavailable}");
        }

        var handler = new CookieJar(new CookieContainer()) { InnerHandler = _app!.GetTestServer().CreateHandler() };
        return new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
    }

    public T Get<T>()
        where T : notnull => _app!.Services.GetRequiredService<T>();

    /// <summary>O esquema padrão do app (outro, quando o app escolhe pela rota).</summary>
    protected virtual string DefaultScheme => SessionAuthenticationDefaults.Scheme;

    /// <summary>O que um app de prova mais completo registra além da identidade.</summary>
    protected virtual void ConfigureServices(WebApplicationBuilder builder, AuthenticationBuilder authentication)
    {
    }

    /// <summary>As rotas que um app de prova mais completo acrescenta.</summary>
    protected virtual void Map(WebApplication app)
    {
    }

    /// <summary>Cria uma empresa com dona direto pelo caso de uso (sem passar pelo navegador).</summary>
    public async Task<CurrentUserResponse> SignUpDirectlyAsync(ExternalIdentityInfo identity, string company)
    {
        await using var scope = _app!.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<Mediator.ISender>()
            .Send(new CompleteExternalSignup.Command(identity, company), TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value.User;
    }

    /// <summary>A organização do provedor de identidade ligada à empresa, como está no banco.</summary>
    public async Task<string?> OrganizationOfAsync(Guid tenantId)
    {
        await using var scope = _app!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WebTestContext>();
        return await db.Companies
            .Where(company => company.Id == tenantId)
            .Select(company => company.OrganizationId)
            .SingleAsync(TestContext.Current.CancellationToken);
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

        GC.SuppressFinalize(this);
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_server);
        await connection.OpenAsync();
#pragma warning disable CA2100 // Nome de banco gerado aqui (prefixo + Guid), nunca entrada externa.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }

    private sealed class CookieJar(CookieContainer cookies) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (cookies.GetCookieHeader(uri) is { Length: > 0 } header)
            {
                request.Headers.Add("Cookie", header);
            }

            var response = await base.SendAsync(request, cancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var setCookie in setCookies)
                {
                    cookies.SetCookies(uri, setCookie);
                }
            }

            return response;
        }
    }
}

/// <summary>Os apps do ecossistema da prova: este app e um vizinho cujo id é o <c>sub</c> de quem perguntou.</summary>
internal sealed class EchoEcosystemApps : IEcosystemApps
{
    public Task<IReadOnlyList<EcosystemApp>> ListForAsync(string subject, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EcosystemApp>>(
        [
            new("app", "App de prova", "Este app", "https://app.test/", EcosystemApp.AppsGroup, Current: true),
            new(subject, "Vizinho", "Outro app da pessoa", "https://vizinho.test/", EcosystemApp.AppsGroup, Current: false),
        ]);
}
