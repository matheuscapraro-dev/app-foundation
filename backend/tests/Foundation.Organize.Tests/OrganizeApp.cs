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
using Foundation.Assignment;
using Foundation.Assignment.AspNetCore;
using Foundation.Help;
using Foundation.Help.AspNetCore;
using Foundation.Identity;
using Foundation.Labels;
using Foundation.Labels.AspNetCore;
using Foundation.Persistence;
using Foundation.Realtime;
using Foundation.Views;
using Foundation.Views.AspNetCore;
using Foundation.Web;
using Testcontainers.PostgreSql;

namespace Foundation.Organize.Tests;

public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }
}

public sealed class OrganizeTestContext(DbContextOptions<OrganizeTestContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), IIdentityDbContext, ILabelsDbContext, IViewsDbContext, IHelpDbContext, IAssignmentDbContext
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    public DbSet<LabelGroup> LabelGroups => Set<LabelGroup>();

    public DbSet<Label> Labels => Set<Label>();

    public DbSet<LabelAssignment> LabelAssignments => Set<LabelAssignment>();

    public DbSet<SavedView> SavedViews => Set<SavedView>();

    public DbSet<HelpState> HelpStates => Set<HelpState>();

    public DbSet<AssignmentRule> AssignmentRules => Set<AssignmentRule>();

    IQueryable<TenantBase> IIdentityDbContext.Tenants => Companies;

    protected override Type? TenantEntityType => typeof(Company);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddFoundationIdentity<Company>();
        modelBuilder.AddDomainEventOutbox();
        modelBuilder.AddFoundationRealtime<Company>();
        modelBuilder.AddFoundationLabels<Company>();
        modelBuilder.AddFoundationViews<Company>();
        modelBuilder.AddFoundationHelp<Company>();
        modelBuilder.AddFoundationAssignment<Company>();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>As permissões do app de prova.</summary>
public static class TestPermissions
{
    public const string Read = "tasks:read";
    public const string Write = "tasks:write";
    public const string Manage = "settings:manage";
}

/// <summary>Atendente lê e escreve; gestor e acima também configuram.</summary>
public sealed class TestRolePermissions : IRolePermissions
{
    private static readonly IReadOnlySet<string> Agent = new HashSet<string> { TestPermissions.Read, TestPermissions.Write };
    private static readonly IReadOnlySet<string> All = new HashSet<string> { TestPermissions.Read, TestPermissions.Write, TestPermissions.Manage };

    public IReadOnlySet<string> For(Role role) => role == Role.Agent ? Agent : All;
}

/// <summary>Os canais de prova, recortes da porta de conversas.</summary>
public sealed class TestChannels : IAssignmentScopeSource
{
    public string EntryPoint => "conversation.new";

    public Task<IReadOnlyList<AssignmentScopeOption>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssignmentScopeOption>>([new("whatsapp", "WhatsApp comercial"), new("email", "E-mail de vendas")]);
}

/// <summary>Um passo da empresa (há etiqueta?) e um pessoal (a pessoa salvou uma visão?).</summary>
public sealed class LabelsStep(OrganizeTestContext db) : ISetupStep
{
    public string Id => "labels";
    public SetupScope Scope => SetupScope.Company;
    public string Title => "Criar as etiquetas";
    public string Description => "Etiquetas organizam as tarefas.";
    public string Href => "/settings/labels";
    public string? Permission => TestPermissions.Manage;

    public Task<bool> IsDoneAsync(Guid userId, CancellationToken cancellationToken) => db.Labels.AnyAsync(cancellationToken);
}

public sealed class FirstViewStep(OrganizeTestContext db) : ISetupStep
{
    public string Id => "first-view";
    public SetupScope Scope => SetupScope.Personal;
    public string Title => "Salvar a sua primeira visão";
    public string Description => "Os filtros que você mais usa a um clique.";
    public string Href => "/tasks";
    public string? Permission => TestPermissions.Write;

    public Task<bool> IsDoneAsync(Guid userId, CancellationToken cancellationToken) =>
        db.SavedViews.AnyAsync(view => view.OwnerId == userId, cancellationToken);
}

/// <summary>Um passo que não vale neste ambiente: não aparece.</summary>
public sealed class UnavailableStep : ISetupStep
{
    public string Id => "telegram";
    public SetupScope Scope => SetupScope.Personal;
    public string Title => "Ligar o Telegram";
    public string Description => "Avisos no celular.";
    public string Href => "/settings/notifications";
    public string? Permission => null;
    public bool IsAvailable => false;

    public Task<bool> IsDoneAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>
/// Um app mínimo com as etiquetas, as visões e a ajuda da plataforma num Postgres de verdade (Docker ou
/// <c>FOUNDATION_TEST_DATABASE</c>), um banco por classe de prova. A sessão vem de <c>X-User</c>,
/// <c>X-Tenant</c> e <c>X-Permissions</c> (separadas por vírgula).
/// </summary>
public sealed class OrganizeApp : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _database;
    private string? _unavailable;
    private WebApplication? _app;

    public HttpClient Client => Ready().GetTestClient();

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

        _database = $"organize_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
        var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = connectionString,
            ["Outbox:PollingInterval"] = "00:00:00.100",
            ["RateLimiting:GlobalPermitsPerMinute"] = "100000",
            ["RateLimiting:TenantPermitsPerMinute"] = "100000",
        });

        var services = builder.Services;
        services.AddFoundationPersistence();
        services.AddDomainEventOutbox(typeof(Label).Assembly);
        services.AddDbContext<OrganizeTestContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddScoped<IIdentityDbContext>(provider => provider.GetRequiredService<OrganizeTestContext>());
        services.AddDomainEventProcessing<OrganizeTestContext>();
        services.AddFoundationRealtime<OrganizeTestContext>();
        services.AddFoundationLabels<OrganizeTestContext>(options =>
        {
            options.Scopes.Add(new LabelScope("task", "Tarefas"));
            options.Scopes.Add(new LabelScope("project", "Projetos"));
            options.MaxPerItem = 3;
            options.ReadPermission = TestPermissions.Read;
            options.WritePermission = TestPermissions.Write;
            options.ManagePermission = TestPermissions.Manage;
        });
        services.AddFoundationViews<OrganizeTestContext>(options =>
        {
            options.Boards.Add("tasks");
            options.UsePermission = TestPermissions.Read;
            options.ManageSharedPermission = TestPermissions.Manage;
        });
        services.AddFoundationHelp<OrganizeTestContext>();
        services.AddSingleton<IRolePermissions, TestRolePermissions>();
        services.AddFoundationAssignment<OrganizeTestContext>(options =>
        {
            options.EntryPoints.Add(new AssignmentEntryPoint("quote.request", "Pedidos de orçamento", "Os pedidos que chegam dos vendedores.", TestPermissions.Write));
            options.EntryPoints.Add(new AssignmentEntryPoint("conversation.new", "Conversas novas", "Quem fala com a empresa pela primeira vez.", TestPermissions.Write, "Canal"));
            options.EntryPoints.Add(new AssignmentEntryPoint("approval", "Aprovações", "O que precisa de quem configura.", TestPermissions.Manage));
            options.ReadPermission = TestPermissions.Read;
            options.ManagePermission = TestPermissions.Manage;
        });
        services.AddAssignmentScopes<TestChannels>();
        services.AddSetupStep<LabelsStep>();
        services.AddSetupStep<UnavailableStep>();
        services.AddSetupStep<FirstViewStep>();
        services.AddFoundationWeb();
        services.AddAuthentication(HeaderAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.SchemeName, null);
        services.AddScoped<ClaimsUserContext>();
        services.AddScoped<IUserContext>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddSingleton<IPermissionEvaluator, ClaimPermissions>();

        _app = builder.Build();
        _app.UseFoundationWeb();
        _app.MapFoundationLabels();
        _app.MapFoundationViews();
        _app.MapFoundationHelp();
        _app.MapFoundationAssignment();

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<OrganizeTestContext>().Database.EnsureCreatedAsync();
        }

        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Uma empresa com as pessoas dadas como membros; devolve o id dela e o das pessoas.</summary>
    public Task<(Guid Tenant, Guid[] People)> NewCompanyAsync(params string[] names) => NewCompanyAsync(Role.Agent, names);

    /// <summary>Uma empresa com as pessoas dadas como membros, todas com o papel dado.</summary>
    public async Task<(Guid Tenant, Guid[] People)> NewCompanyAsync(Role role, params string[] names)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrganizeTestContext>();
        var company = new Company($"Empresa {Guid.NewGuid():N}");
        db.Companies.Add(company);
        var ids = new Guid[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            var email = $"{Guid.NewGuid():N}@prova.test";
            var user = User.CreateFromExternal(new ExternalIdentityInfo("foundation", Guid.NewGuid().ToString("N"), email, true, names[i]), email, true, DateTimeOffset.UtcNow);
            db.Users.Add(user);
            db.Memberships.Add(Membership.Create(company.Id, user.Id, role));
            ids[i] = user.Id;
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (company.Id, ids);
    }

    /// <summary>Roda <paramref name="work"/> no escopo de uma empresa, como um caso de uso do app.</summary>
    public async Task<T> InTenantAsync<T>(Guid tenant, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        return await work(scope.ServiceProvider);
    }

    public static HttpRequestMessage As(HttpMethod method, string path, Guid user, Guid tenant, string permissions, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add("X-User", user.ToString());
        request.Headers.Add("X-Tenant", tenant.ToString());
        request.Headers.Add("X-Permissions", permissions);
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

            List<Claim> claims = [new("sub", user.ToString()), new("tenant_id", Request.Headers["X-Tenant"].ToString())];
            claims.AddRange(Request.Headers["X-Permissions"].ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(permission => new Claim("permission", permission)));
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName, "sub", "role"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }

    public sealed class ClaimsUserContext(IHttpContextAccessor accessor) : IUserContext
    {
        private ClaimsPrincipal? User => accessor.HttpContext?.User;

        public bool IsAuthenticated => UserId is not null;

        public Guid? UserId => Guid.TryParse(User?.FindFirstValue("sub"), out var id) ? id : null;

        public Guid? TenantId => Guid.TryParse(User?.FindFirstValue("tenant_id"), out var id) ? id : null;
    }

    private sealed class ClaimPermissions : IPermissionEvaluator
    {
        public bool HasPermission(ClaimsPrincipal user, string permission) => user.HasClaim("permission", permission);
    }
}
