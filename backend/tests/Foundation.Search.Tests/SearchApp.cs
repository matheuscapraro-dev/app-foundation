using System.Globalization;
using System.Security.Claims;
using System.Text;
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
using Foundation.Domain;
using Foundation.Identity;
using Foundation.Persistence;
using Foundation.Search.AspNetCore;
using Foundation.Web;
using Testcontainers.PostgreSql;

namespace Foundation.Search.Tests;

public sealed class Company : TenantBase
{
    private Company()
    {
    }

    public Company(string name) : base(name)
    {
    }
}

/// <summary>Uma pasta do app de prova: o nome entra no título dos memorandos dela.</summary>
public sealed class Folder : Entity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Name { get; set; } = null!;
}

/// <summary>Um memorando: o conteúdo escrito que entra na busca. Os secretos pedem permissão.</summary>
public sealed class Memo : Entity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid FolderId { get; set; }

    public string Text { get; set; } = null!;

    public bool Secret { get; set; }

    /// <summary>Escondido de quem não é <see cref="OwnerId"/> (a regra além da permissão).</summary>
    public bool Private { get; set; }

    public Guid? OwnerId { get; set; }

    public DateTimeOffset WrittenAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SearchTestContext(DbContextOptions<SearchTestContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), ISearchDbContext
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Folder> Folders => Set<Folder>();

    public DbSet<Memo> Memos => Set<Memo>();

    public DbSet<SearchChunk> SearchChunks => Set<SearchChunk>();

    protected override Type? TenantEntityType => typeof(Company);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Company>().ToTable("tenants");
        modelBuilder.Entity<Folder>();
        modelBuilder.Entity<Memo>();
        modelBuilder.AddFoundationSearch<Company>();
        base.OnModelCreating(modelBuilder);
    }
}

public static class TestPermissions
{
    public const string Secrets = "secrets:read";
}

/// <summary>Os memorandos comuns: qualquer pessoa da empresa vê; os privados, só o dono.</summary>
public class MemoSource(SearchTestContext db, IUserContext user) : ISearchSource
{
    public virtual string Kind => "memo";

    public virtual string? Permission => null;

    protected virtual bool Secret => false;

    public async Task<SearchDocument?> ReadAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        var memo = await db.Memos.IgnoreQueryFilters().AsNoTracking()
            .Where(candidate => candidate.Id == sourceId && candidate.Secret == Secret)
            .Select(candidate => new
            {
                candidate.TenantId,
                candidate.Text,
                candidate.FolderId,
                candidate.WrittenAt,
                Folder = db.Folders.IgnoreQueryFilters().Where(folder => folder.Id == candidate.FolderId).Select(folder => folder.Name).FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return memo is null
            ? null
            : new SearchDocument(
                memo.TenantId,
                $"Memorando da pasta {memo.Folder}",
                memo.Text,
                memo.WrittenAt,
                $"/folders/{memo.FolderId}?memo={sourceId}",
                [$"tests/folder/{memo.FolderId}"]);
    }

    public IQueryable<Guid> SourceIds() => db.Memos.IgnoreQueryFilters().Where(memo => memo.Secret == Secret).Select(memo => memo.Id);

    public async Task<IReadOnlySet<Guid>> HiddenAsync(IReadOnlyCollection<SearchHit> hits, CancellationToken cancellationToken)
    {
        var ids = hits.Select(hit => hit.SourceId).ToArray();
        var me = user.UserId;
        var hidden = await db.Memos.AsNoTracking()
            .Where(memo => ids.Contains(memo.Id) && memo.Private && memo.OwnerId != me)
            .Select(memo => memo.Id)
            .ToListAsync(cancellationToken);
        return hidden.ToHashSet();
    }
}

/// <summary>Os memorandos secretos: só com <see cref="TestPermissions.Secrets"/>.</summary>
public sealed class SecretMemoSource(SearchTestContext db, IUserContext user) : MemoSource(db, user)
{
    public override string Kind => "secret";

    public override string? Permission => TestPermissions.Secrets;

    protected override bool Secret => true;
}

/// <summary>
/// Um modelo de embeddings de mentira, determinístico: cada palavra (sem acento, pelo radical) liga uma
/// posição do vetor, e alguns sinônimos caem na mesma posição: "segunda via do boleto" acha "a fatura
/// venceu", sem nenhuma palavra em comum.
/// </summary>
public sealed class TestEmbedder : ITextEmbedder
{
    private static readonly Dictionary<string, string> Synonyms = new(StringComparer.Ordinal)
    {
        ["bolet"] = "pagam",
        ["fatur"] = "pagam",
        ["cobra"] = "pagam",
        ["venci"] = "pagam",
    };

    public string Model => "teste-palavras-v1";

    public bool IsAvailable => true;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<float[]>>([.. texts.Select(Embed)]);

    private static float[] Embed(string text)
    {
        var vector = new float[EmbeddingOptions.Dimensions];
        var folded = new StringBuilder();
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : ' ');
            }
        }

        foreach (var word in folded.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 4))
        {
            var stem = word.Length > 5 ? word[..5] : word;
            stem = Synonyms.GetValueOrDefault(stem, stem);
            var hash = stem.Aggregate(17, (current, character) => unchecked((current * 31) + character));
            vector[(int)((uint)hash % EmbeddingOptions.Dimensions)] += 1;
        }

        var norm = MathF.Sqrt(vector.Sum(value => value * value));
        if (norm == 0)
        {
            vector[0] = 1;
            return vector;
        }

        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] /= norm;
        }

        return vector;
    }
}

/// <summary>
/// Um app mínimo com a busca da plataforma num Postgres de verdade (Docker ou <c>FOUNDATION_TEST_DATABASE</c>),
/// um banco por classe de prova; com <c>FOUNDATION_TEST_POSTGRES_IMAGE</c> (uma imagem com pgvector), o
/// significado é provado também. A sessão vem de <c>X-User</c>, <c>X-Tenant</c> e <c>X-Permissions</c>.
/// </summary>
public sealed class SearchApp : IAsyncLifetime
{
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
                var image = Environment.GetEnvironmentVariable("FOUNDATION_TEST_POSTGRES_IMAGE") is { Length: > 0 } custom ? custom : "postgres:17-alpine";
                _container = new PostgreSqlBuilder(image).Build();
                await _container.StartAsync();
                _server = _container.GetConnectionString();
            }
            catch (DotNet.Testcontainers.Builders.DockerUnavailableException exception)
            {
                _unavailable = exception.Message;
                return;
            }
        }

        _database = $"search_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
        var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = connectionString,
            ["RateLimiting:GlobalPermitsPerMinute"] = "100000",
            ["RateLimiting:TenantPermitsPerMinute"] = "100000",
        });

        var services = builder.Services;
        services.AddFoundationPersistence();
        services.AddDbContext<SearchTestContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(provider.GetRequiredService<EntityStampingInterceptor>()));
        services.AddSingleton<ITextEmbedder, TestEmbedder>();
        services.AddFoundationSearch<SearchTestContext>();
        services.AddSearchSource<MemoSource>();
        services.AddSearchSource<SecretMemoSource>();
        services.AddFoundationSearchMaintenance();
        services.AddFoundationWeb();
        services.AddAuthentication(HeaderAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.SchemeName, null);
        services.AddScoped<ClaimsUserContext>();
        services.AddScoped<IUserContext>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddSingleton<IPermissionEvaluator, ClaimPermissions>();

        _app = builder.Build();
        _app.UseFoundationWeb();
        _app.MapFoundationSearch();

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SearchTestContext>().Database.EnsureCreatedAsync();
        }

        // A manutenção não roda sozinha (Search:Maintenance:Enabled desligado): as provas chamam cada passo.
        await _app.StartAsync(TestContext.Current.CancellationToken);
        await _app.Services.GetRequiredService<SearchMaintenance>().PrepareAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Uma empresa nova com uma pasta; devolve os ids.</summary>
    public async Task<(Guid Tenant, Guid Folder)> NewCompanyAsync(string folder = "Geral")
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SearchTestContext>();
        var company = new Company($"Empresa {Guid.NewGuid():N}");
        db.Companies.Add(company);
        var created = new Folder { TenantId = company.Id, Name = folder };
        db.Folders.Add(created);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (company.Id, created.Id);
    }

    /// <summary>Grava um memorando e, como o handler do evento do app faria, refaz o trecho dele.</summary>
    public async Task<Guid> WriteAsync(Guid tenant, Guid folder, string text, bool secret = false, Guid? privateTo = null, bool index = true)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        var db = scope.ServiceProvider.GetRequiredService<SearchTestContext>();
        var memo = new Memo { TenantId = tenant, FolderId = folder, Text = text, Secret = secret, Private = privateTo is not null, OwnerId = privateTo };
        db.Memos.Add(memo);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        if (index)
        {
            await scope.ServiceProvider.GetRequiredService<SearchIndex>().RefreshAsync(secret ? "secret" : "memo", memo.Id, TestContext.Current.CancellationToken);
        }

        return memo.Id;
    }

    /// <summary>Roda <paramref name="work"/> no escopo de uma empresa, como um caso de uso do app.</summary>
    public async Task<T> InTenantAsync<T>(Guid tenant, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = Ready().Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        return await work(scope.ServiceProvider);
    }

    public static HttpRequestMessage As(string path, Guid user, Guid tenant, string permissions = "")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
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
