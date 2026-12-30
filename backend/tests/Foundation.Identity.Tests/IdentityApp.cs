using System.Collections.Frozen;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Foundation.Application;
using Foundation.Application.Behaviors;
using Foundation.Persistence;
using Testcontainers.PostgreSql;

namespace Foundation.Identity.Tests;

/// <summary>A empresa do app de prova, herdeira da da plataforma, com um campo só dela.</summary>
public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }

    public string? Segment { get; private set; }
}

public sealed class IdentityTestContext(DbContextOptions<IdentityTestContext> options, ITenantContext tenantContext)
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

/// <summary>Quem está logado na "requisição" (um escopo de DI), como a camada web do app diria.</summary>
public sealed class TestSession : ISessionUser, IClientInfo
{
    public bool IsAuthenticated => UserId is not null;

    public Guid? UserId { get; set; }

    public Guid? TenantId { get; set; }

    public Guid? SessionId { get; set; }

    public Role? Role { get; set; }

    public DateTimeOffset? AuthenticatedAt { get; set; }

    public string? IpAddress => "203.0.113.7";

    public string? UserAgent => "provas";
}

public sealed class RolePermissions : IRolePermissions
{
    public const string OrdersRead = "orders:read";
    public const string UsersManage = "users:manage";

    public IReadOnlySet<string> For(Role role) => role switch
    {
        Role.Owner or Role.Admin => FrozenSet.ToFrozenSet([OrdersRead, UsersManage]),
        _ => FrozenSet.ToFrozenSet([OrdersRead]),
    };
}

public sealed class CompanyProvisioner(IdentityTestContext db) : ITenantProvisioner
{
    public TenantBase Provision(string name)
    {
        var company = new Company(name);
        db.Companies.Add(company);
        return company;
    }
}

public sealed class CapturingMailer : IInvitationMailer
{
    public List<InvitationEmail> Sent { get; } = [];

    public Task SendAsync(InvitationEmail invitation, CancellationToken cancellationToken)
    {
        Sent.Add(invitation);
        return Task.CompletedTask;
    }
}

/// <summary>O app desfazendo algo da pessoa que sai, gravado junto com a saída.</summary>
public sealed class OffboardingHook(SecurityLog securityLog) : IMemberRemovalHook
{
    public const string Offboarded = "member.offboarded";

    public Task OnRemovingAsync(Guid userId, Guid removedBy, CancellationToken cancellationToken)
    {
        securityLog.Record(Offboarded, userId, tenantId: null, removedBy.ToString());
        return Task.CompletedTask;
    }
}

public sealed class FixedRealtimeCursor : IRealtimeCursor
{
    public Task<long> GetLastSeqAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(42L);
}

/// <summary>
/// Um app mínimo com a identidade da plataforma, num Postgres de verdade (Docker ou
/// <c>FOUNDATION_TEST_DATABASE</c>), com um banco próprio por classe de prova. Cada "requisição" é um
/// escopo de DI com a sua sessão (<see cref="Request"/>).
/// </summary>
public sealed class IdentityApp : IAsyncLifetime
{
    /// <summary>A identidade de um serviço (como o cérebro): tem usuário e vínculo, mas não é da equipe.</summary>
    public const string ServiceSubject = "app-servico";

    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _database;
    private string? _unavailable;
    private ServiceProvider? _services;

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 10, 21, 12, 0, 0, TimeSpan.Zero));

    public CapturingMailer Mailer { get; } = new();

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

        _database = $"identity_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
        var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:AllowSelfSignup"] = "true",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddLogging();
        services.AddFoundationPersistence();
        services.AddDomainEventOutbox(typeof(User).Assembly);
        services.AddDbContext<IdentityTestContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddScoped<IIdentityDbContext>(provider => provider.GetRequiredService<IdentityTestContext>());
        services.AddScoped<TestSession>();
        services.AddScoped<ISessionUser>(provider => provider.GetRequiredService<TestSession>());
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<TestSession>());
        services.AddScoped<IClientInfo>(provider => provider.GetRequiredService<TestSession>());
        services.AddSingleton<IRolePermissions, RolePermissions>();
        services.AddScoped<ITenantProvisioner, CompanyProvisioner>();
        services.AddSingleton<IInvitationMailer>(Mailer);
        services.AddSingleton<IRealtimeCursor, FixedRealtimeCursor>();
        services.AddScoped<IMemberRemovalHook, OffboardingHook>();
        services.AddFoundationIdentity();
        services.Configure<ServiceIdentityOptions>(options => options.Subjects.Add(ServiceSubject));
        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.Assemblies = [typeof(IdentityDependencyInjection)];
            options.PipelineBehaviors = [typeof(ValidationBehavior<,>)];
        });
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityTestContext>().Database.EnsureCreatedAsync();
    }

    /// <summary>Uma requisição: o escopo, a empresa dele e quem está logado (nulo é anônimo).</summary>
    public Request Begin(SignedIn? session = null)
    {
        if (_unavailable is not null)
        {
            Assert.Skip($"Sem Docker para o Postgres: {_unavailable}");
        }

        var scope = _services!.CreateAsyncScope();
        if (session is not null)
        {
            var user = scope.ServiceProvider.GetRequiredService<TestSession>();
            user.UserId = session.UserId;
            user.TenantId = session.TenantId;
            user.SessionId = session.SessionId;
            user.Role = session.Role;
            user.AuthenticatedAt = Clock.GetUtcNow();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(session.TenantId);
        }

        return new Request(scope);
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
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

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_server);
        await connection.OpenAsync();
#pragma warning disable CA2100 // Nome de banco gerado aqui (prefixo + Guid), nunca entrada externa.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>Uma sessão aberta, para as próximas requisições entrarem com ela.</summary>
public sealed record SignedIn(Guid UserId, Guid TenantId, Guid SessionId, Role Role, string Token);

public sealed class Request(AsyncServiceScope scope) : IAsyncDisposable
{
    public IServiceProvider Services => scope.ServiceProvider;

    public IdentityTestContext Db => Services.GetRequiredService<IdentityTestContext>();

    public ValueTask<TResponse> Send<TResponse>(ICommand<TResponse> command) =>
        Services.GetRequiredService<ISender>().Send(command, TestContext.Current.CancellationToken);

    public ValueTask<TResponse> Send<TResponse>(IQuery<TResponse> query) =>
        Services.GetRequiredService<ISender>().Send(query, TestContext.Current.CancellationToken);

    public T Get<T>()
        where T : notnull => Services.GetRequiredService<T>();

    public ValueTask DisposeAsync() => scope.DisposeAsync();
}
