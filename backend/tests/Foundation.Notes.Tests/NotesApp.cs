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
using Foundation.Files;
using Foundation.Identity;
using Foundation.Notes.AspNetCore;
using Foundation.Notifications;
using Foundation.Notifications.AspNetCore;
using Foundation.Persistence;
using Foundation.Realtime;
using Foundation.Web;
using Foundation.Storage;
using Foundation.Storage.InMemory;
using Testcontainers.PostgreSql;

namespace Foundation.Notes.Tests;

public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }
}

public sealed class NotesTestContext(DbContextOptions<NotesTestContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), INotesDbContext
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();


    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    public DbSet<Note> Notes => Set<Note>();

    public DbSet<NoteAttachment> NoteAttachments => Set<NoteAttachment>();

    IQueryable<TenantBase> IIdentityDbContext.Tenants => Companies;

    protected override Type? TenantEntityType => typeof(Company);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddFoundationIdentity<Company>();
        modelBuilder.AddDomainEventOutbox();
        modelBuilder.AddFoundationRealtime<Company>();
        modelBuilder.AddFoundationNotifications<Company>();
        modelBuilder.AddFoundationFiles<Company>();
        modelBuilder.AddFoundationNotes<Company>();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>
/// Os alvos do app de prova (<c>tasks/task/&lt;id&gt;</c>): o id que termina em "readonly" só se lê, em
/// "hidden" não se vê e em "gone" sumiu (não se descreve mais).
/// </summary>
public sealed class TestTargets : INoteTargets
{
    public Task<NoteAccess> AccessAsync(string target, CancellationToken cancellationToken) => Task.FromResult(
        !target.StartsWith("tasks/task/", StringComparison.Ordinal) || target.EndsWith("hidden", StringComparison.Ordinal) ? NoteAccess.None
        : target.EndsWith("readonly", StringComparison.Ordinal) ? NoteAccess.Read
        : NoteAccess.Write);

    public Task<IReadOnlyDictionary<string, NoteTargetInfo>> DescribeAsync(IReadOnlyCollection<string> targets, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, NoteTargetInfo>>(targets
            .Where(target => !target.EndsWith("gone", StringComparison.Ordinal))
            .ToDictionary(target => target, target => new NoteTargetInfo($"a tarefa {target["tasks/task/".Length..]}", $"/tasks/{target["tasks/task/".Length..]}")));
}

/// <summary>
/// Um app mínimo com as notas da plataforma num Postgres de verdade (Docker ou <c>FOUNDATION_TEST_DATABASE</c>),
/// um banco por classe de prova, e o storage em memória. A sessão vem de <c>X-User</c> e <c>X-Tenant</c>; a
/// outbox entrega neste processo (os avisos de menção nascem por ela).
/// </summary>
public sealed class NotesApp : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _database;
    private string? _unavailable;
    private WebApplication? _app;

    public InMemoryBlobStore Storage { get; } = new();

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

        _database = $"notes_{Guid.CreateVersion7():N}";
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
        services.AddDomainEventOutbox(typeof(Notification).Assembly, typeof(StoredFile).Assembly, typeof(Note).Assembly);
        services.AddDbContext<NotesTestContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<SoftDeleteInterceptor>(),
                provider.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddScoped<IIdentityDbContext>(provider => provider.GetRequiredService<NotesTestContext>());
        services.AddDomainEventProcessing<NotesTestContext>();
        services.AddFoundationRealtime<NotesTestContext>();
        services.AddFoundationNotifications<NotesTestContext>();
        services.AddSingleton<IBlobStore>(Storage);
        services.AddSingleton<IBlobUrlSigner>(Storage);
        services.AddFoundationFiles<NotesTestContext>();
        services.AddFoundationNotes<NotesTestContext>("tasks");
        services.AddScoped<INoteTargets, TestTargets>();
        services.AddFoundationWeb();
        services.AddAuthentication(HeaderAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.SchemeName, null);
        services.AddScoped<ClaimsUserContext>();
        services.AddScoped<IUserContext>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddSingleton<IPermissionEvaluator, NoPermissions>();

        _app = builder.Build();
        _app.UseFoundationWeb();
        _app.MapFoundationNotes();
        _app.MapFoundationNotifications();

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<NotesTestContext>().Database.EnsureCreatedAsync();
        }

        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Uma empresa com as pessoas dadas como membros; devolve o id dela e o das pessoas.</summary>
    public async Task<(Guid Tenant, Guid[] People)> NewCompanyAsync(params string[] names)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotesTestContext>();
        var company = new Company($"Empresa {Guid.NewGuid():N}");
        db.Companies.Add(company);
        var ids = new Guid[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            var email = $"{Guid.NewGuid():N}@prova.test";
            var user = User.CreateFromExternal(new ExternalIdentityInfo("foundation", Guid.NewGuid().ToString("N"), email, true, names[i]), email, true, DateTimeOffset.UtcNow);
            db.Users.Add(user);
            db.Memberships.Add(Membership.Create(company.Id, user.Id, Role.Agent));
            ids[i] = user.Id;
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (company.Id, ids);
    }

    public async Task<T> QueryAsync<T>(Func<NotesTestContext, Task<T>> query)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<NotesTestContext>());
    }

    public static HttpRequestMessage As(HttpMethod method, string path, Guid user, Guid tenant, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add("X-User", user.ToString());
        request.Headers.Add("X-Tenant", tenant.ToString());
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

    private sealed class NoPermissions : IPermissionEvaluator
    {
        public bool HasPermission(ClaimsPrincipal user, string permission) => false;
    }
}
