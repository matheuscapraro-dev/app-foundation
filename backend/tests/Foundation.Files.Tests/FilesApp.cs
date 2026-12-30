using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Foundation.Application;
using Foundation.Identity;
using Foundation.Persistence;
using Foundation.Storage;
using Foundation.Storage.InMemory;
using Testcontainers.PostgreSql;

namespace Foundation.Files.Tests;

public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }
}

/// <summary>Um anexo de prova: o que um módulo do app guardaria para dizer que usa o arquivo.</summary>
public sealed class Attachment
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public Guid FileId { get; init; }
}

public sealed class FilesTestContext(DbContextOptions<FilesTestContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), IIdentityDbContext, IFilesDbContext
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    IQueryable<TenantBase> IIdentityDbContext.Tenants => Companies;

    protected override Type? TenantEntityType => typeof(Company);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddFoundationIdentity<Company>();
        modelBuilder.AddDomainEventOutbox();
        modelBuilder.AddFoundationFiles<Company>();
        modelBuilder.Entity<Attachment>().ToTable("attachments");
        base.OnModelCreating(modelBuilder);
    }
}

public sealed class AttachmentUsage(FilesTestContext db) : IStoredFileUsage
{
    public IQueryable<Guid> UsedFileIds() => db.Attachments.Select(attachment => attachment.FileId);
}

/// <summary>Os usos de prova.</summary>
public static class TestPolicies
{
    public static readonly FilePolicy Attachment = new("task.attachment", 1024 * 1024, [.. FileTypes.Documents, .. FileTypes.Images]);

    /// <summary>Um uso que não é enviado pela tela (não registrado): a limpeza não o toca.</summary>
    public static readonly FilePolicy Inbound = new("channel.inbound", 1024 * 1024, FileTypes.Images);
}

/// <summary>
/// Os arquivos da plataforma num Postgres de verdade (Docker ou <c>FOUNDATION_TEST_DATABASE</c>), um banco
/// por classe de prova, com o storage em memória e o relógio na mão da prova.
/// </summary>
public sealed class FilesApp : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _database;
    private string? _unavailable;
    private ServiceProvider? _services;

    public InMemoryBlobStore Storage { get; } = new();

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public IServiceProvider Services => Ready();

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

        _database = $"files_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
        var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Files:QuotaBytes"] = "3000000" })
            .Build());
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddFoundationPersistence();
        services.AddDomainEventOutbox(typeof(StoredFile).Assembly);
        services.AddDbContext<FilesTestContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddScoped<TestActor>();
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<TestActor>());
        services.AddSingleton<IBlobStore>(Storage);
        services.AddSingleton<IBlobUrlSigner>(Storage);
        services.AddFoundationFiles<FilesTestContext>();
        services.AddFilePolicy(TestPolicies.Attachment);
        services.AddStoredFileUsage<AttachmentUsage>();
        services.AddScoped<FileJanitor<FilesTestContext>>();
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FilesTestContext>().Database.EnsureCreatedAsync();
    }

    /// <summary>Uma empresa com uma pessoa; devolve os dois ids.</summary>
    public async Task<(Guid Tenant, Guid Person)> NewCompanyAsync()
    {
        await using var scope = Ready().CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FilesTestContext>();
        var company = new Company($"Empresa {Guid.NewGuid():N}");
        db.Companies.Add(company);
        var email = $"{Guid.NewGuid():N}@prova.test";
        var user = User.CreateFromExternal(new ExternalIdentityInfo("foundation", Guid.NewGuid().ToString("N"), email, true, "Ana"), email, true, DateTimeOffset.UtcNow);
        db.Users.Add(user);
        db.Memberships.Add(Membership.Create(company.Id, user.Id, Role.Agent));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (company.Id, user.Id);
    }

    /// <summary>Um escopo como o de uma requisição: a empresa e quem age.</summary>
    public async Task<T> InScopeAsync<T>(Guid tenant, Guid? actor, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = Ready().CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        scope.ServiceProvider.GetRequiredService<TestActor>().UserId = actor;
        return await work(scope.ServiceProvider);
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

    private ServiceProvider Ready()
    {
        if (_unavailable is not null)
        {
            Assert.Skip($"Sem Docker para o Postgres: {_unavailable}");
        }

        return _services!;
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_server) { Database = "postgres" }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public sealed class TestActor : ICurrentActor
    {
        public Guid? UserId { get; set; }
    }
}
