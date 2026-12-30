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
using Foundation.Application.Email;
using Foundation.Identity;
using Foundation.Notifications.AspNetCore;
using Foundation.Persistence;
using Foundation.Realtime;
using Foundation.Web;
using Testcontainers.PostgreSql;

namespace Foundation.Notifications.Tests;

public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }
}

public sealed class NotificationsTestContext(DbContextOptions<NotificationsTestContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), IIdentityDbContext, INotificationsDbContext
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();


    IQueryable<TenantBase> IIdentityDbContext.Tenants => Companies;

    protected override Type? TenantEntityType => typeof(Company);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddFoundationIdentity<Company>();
        modelBuilder.AddDomainEventOutbox();
        modelBuilder.AddFoundationRealtime<Company>();
        modelBuilder.AddFoundationNotifications<Company>();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>Os tipos de aviso do app de prova.</summary>
public static class TestKinds
{
    public static readonly NotificationKind Commented = new("task.commented", "activity", 10, [NotificationChannels.Email], TimeSpan.FromMinutes(10));
    public static readonly NotificationKind Assigned = new("task.assigned", "assignment", 50, [NotificationChannels.Email], TimeSpan.FromMinutes(10));
    public static readonly NotificationKind Completed = new("task.completed", "activity", 5, []);
    public static readonly NotificationKind Mentioned = new("task.mentioned", "mention", 40, [NotificationChannels.Email], TimeSpan.FromMinutes(10), TracksReceipts: true);
}

/// <summary>Escreve como um app escreveria: o alvo some quando o id termina em "gone".</summary>
public sealed class TestRenderer : INotificationRenderer
{
    public Task<IReadOnlyDictionary<Guid, RenderedNotification>> RenderAsync(IReadOnlyList<NotificationToRender> notifications, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, RenderedNotification>>(notifications
            .Where(notification => !notification.Target.EndsWith("gone", StringComparison.Ordinal))
            .ToDictionary(
                notification => notification.Id,
                notification => new RenderedNotification(
                    $"{notification.ActorName ?? "Alguém"}: {notification.Kind} em {notification.Target} ({notification.Count})",
                    notification.Anchor,
                    $"/{notification.Target}")));
}

public sealed class CapturingEmailSender : IEmailSender
{
    private readonly List<EmailMessage> _sent = [];

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_sent)
            {
                return [.. _sent];
            }
        }
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        lock (_sent)
        {
            _sent.Add(message);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Um app mínimo com os avisos da plataforma num Postgres de verdade (Docker ou
/// <c>FOUNDATION_TEST_DATABASE</c>), um banco por classe de prova. A sessão vem de <c>X-User</c> e <c>X-Tenant</c>;
/// a outbox entrega neste processo (o stream recebe os avisos).
/// </summary>
public sealed class NotificationsApp : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _database;
    private string? _unavailable;
    private WebApplication? _app;

    public CapturingEmailSender Emails { get; } = new();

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

        _database = $"notifications_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
        var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = connectionString,
            ["Outbox:PollingInterval"] = "00:00:00.100",
            ["Notifications:Email:Enabled"] = "false",
            ["App:BaseUrl"] = "https://app.exemplo.test",
            ["RateLimiting:GlobalPermitsPerMinute"] = "100000",
            ["RateLimiting:TenantPermitsPerMinute"] = "100000",
        });

        var services = builder.Services;
        services.AddFoundationPersistence();
        services.AddDomainEventOutbox(typeof(Notification).Assembly);
        services.AddDbContext<NotificationsTestContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddScoped<IIdentityDbContext>(provider => provider.GetRequiredService<NotificationsTestContext>());
        services.AddDomainEventProcessing<NotificationsTestContext>();
        services.AddFoundationRealtime<NotificationsTestContext>();
        services.AddFoundationNotifications<NotificationsTestContext>();
        services.AddNotificationKind(TestKinds.Commented);
        services.AddNotificationKind(TestKinds.Assigned);
        services.AddNotificationKind(TestKinds.Completed);
        services.AddNotificationKind(TestKinds.Mentioned);
        services.Configure<ServiceIdentityOptions>(options => options.Subjects.Add(ServiceSubject));
        services.AddScoped<INotificationRenderer, TestRenderer>();
        services.AddSingleton<IEmailSender>(Emails);
        services.AddOptions<AppOptions>().BindConfiguration(AppOptions.SectionName);
        services.AddFoundationNotificationEmails<NotificationsTestContext>();
        services.AddFoundationWeb();
        services.AddAuthentication(HeaderAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.SchemeName, null);
        services.AddScoped<ClaimsUserContext>();
        services.AddScoped<IUserContext>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddSingleton<IPermissionEvaluator, NoPermissions>();
        services.AddMcpServer().WithHttpTransport(options => options.Stateless = true).WithFoundationNotifications();

        _app = builder.Build();
        _app.UseFoundationWeb();
        _app.MapFoundationNotifications();
        _app.MapMcp("/mcp").RequireAuthorization();

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<NotificationsTestContext>().Database.EnsureCreatedAsync();
        }

        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>O <c>sub</c> de uma identidade que não é pessoa (como o cérebro).</summary>
    public const string ServiceSubject = "app-brain";

    /// <summary>A identidade de serviço como membro da empresa (o cérebro precisa do vínculo para o /mcp).</summary>
    public async Task<Guid> NewServiceMemberAsync(Guid tenant)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsTestContext>();
        var email = $"cerebro-{Guid.NewGuid():N}@app.local";
        var user = User.CreateFromExternal(new ExternalIdentityInfo("foundation", ServiceSubject, email, true, "Cérebro"), email, true, DateTimeOffset.UtcNow);
        db.Users.Add(user);
        db.Memberships.Add(Membership.Create(tenant, user.Id, Role.Agent));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return user.Id;
    }

    /// <summary>Uma empresa com as pessoas dadas como membros; devolve o id dela e o das pessoas.</summary>
    public async Task<(Guid Tenant, Guid[] People)> NewCompanyAsync(int people, params string[] names)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsTestContext>();
        var company = new Company($"Empresa {Guid.NewGuid():N}");
        db.Companies.Add(company);
        var ids = new Guid[people];
        for (var i = 0; i < people; i++)
        {
            var name = i < names.Length ? names[i] : $"Pessoa {i}";
            var email = $"{Guid.NewGuid():N}@prova.test";
            var user = User.CreateFromExternal(new ExternalIdentityInfo("foundation", Guid.NewGuid().ToString("N"), email, true, name), email, true, DateTimeOffset.UtcNow);
            db.Users.Add(user);
            db.Memberships.Add(Membership.Create(company.Id, user.Id, Role.Agent));
            ids[i] = user.Id;
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (company.Id, ids);
    }

    /// <summary>Um escopo como o de um handler: a empresa dada e quem age.</summary>
    public async Task InScopeAsync(Guid tenant, Func<IServiceProvider, Task> work, Guid? actor = null)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        scope.ServiceProvider.GetRequiredService<ClaimsUserContext>().Fixed = actor;
        await work(scope.ServiceProvider);
    }

    public async Task<IReadOnlyList<Notification>> NotifyAsync(Guid tenant, NotificationRequest request)
    {
        IReadOnlyList<Notification> touched = [];
        await InScopeAsync(tenant, async services =>
        {
            touched = await services.GetRequiredService<INotifier>().NotifyAsync(request, TestContext.Current.CancellationToken);
            await services.GetRequiredService<NotificationsTestContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        return touched;
    }

    public async Task<List<Notification>> NotificationsOfAsync(Guid recipient)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NotificationsTestContext>().Notifications
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .Where(notification => notification.RecipientId == recipient)
            .OrderBy(notification => notification.CreatedAt)
            .ToListAsync(TestContext.Current.CancellationToken);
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

    /// <summary>Quem está logado: o da requisição, ou o fixado por um escopo de prova.</summary>
    public sealed class ClaimsUserContext(IHttpContextAccessor accessor) : IUserContext
    {
        public Guid? Fixed { get; set; }

        private ClaimsPrincipal? User => accessor.HttpContext?.User;

        public bool IsAuthenticated => UserId is not null;

        public Guid? UserId => Fixed ?? (Guid.TryParse(User?.FindFirstValue("sub"), out var id) ? id : null);

        public Guid? TenantId => Guid.TryParse(User?.FindFirstValue("tenant_id"), out var id) ? id : null;
    }

    private sealed class NoPermissions : IPermissionEvaluator
    {
        public bool HasPermission(ClaimsPrincipal user, string permission) => false;
    }
}
