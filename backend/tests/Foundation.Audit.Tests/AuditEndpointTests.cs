using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Foundation.Application;
using Foundation.Application.Paging;
using Foundation.Audit.AspNetCore;
using Foundation.Identity;
using Foundation.Persistence;
using Foundation.Web;

namespace Foundation.Audit.Tests;

/// <summary>A rota <c>/audit</c> num app mínimo: permissão, regra de leitura do registro e filtros.</summary>
public sealed class AuditEndpointTests(AuditApp app) : IClassFixture<AuditApp>
{
    private const string Read = "audit:read";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> NewDealAsync(Guid tenant, Guid user, string title = "Venda")
    {
        var id = Guid.CreateVersion7();
        using var response = await app.Client.SendAsync(AuditApp.As(HttpMethod.Post, $"/deals/{id}?title={Uri.EscapeDataString(title)}", user, tenant, string.Empty), Ct);
        response.EnsureSuccessStatusCode();
        return id;
    }

    [Fact]
    public async Task The_trail_of_a_record_comes_through_the_route_with_who_did_it()
    {
        var (tenant, user) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var deal = await NewDealAsync(tenant, user);

        using var response = await app.Client.SendAsync(
            AuditApp.As(HttpMethod.Get, $"/audit?entityType=deal&entityId={deal}", user, tenant, Read), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = (await response.Content.ReadFromJsonAsync<PagedResult<AuditEntryResponse>>(AuditApp.Json, Ct))!;
        var entry = Assert.Single(page.Items);
        Assert.Equal((AuditOperation.Created, "deal", user), (entry.Operation, entry.EntityType, entry.Actor.Id));
        Assert.Contains(entry.Changes, change => change.Field == "Title" && change.After!.Value.GetString() == "Venda");
    }

    [Fact]
    public async Task The_name_of_who_did_it_comes_from_the_users_of_the_app_without_any_setup()
    {
        var tenant = Guid.CreateVersion7();
        var user = await app.NewUserAsync("Bia Vendas");
        var deal = await NewDealAsync(tenant, user);

        using var response = await app.Client.SendAsync(
            AuditApp.As(HttpMethod.Get, $"/audit?entityType=deal&entityId={deal}", user, tenant, Read), Ct);

        var page = (await response.Content.ReadFromJsonAsync<PagedResult<AuditEntryResponse>>(AuditApp.Json, Ct))!;
        Assert.Equal((user, "Bia Vendas"), (Assert.Single(page.Items).Actor.Id, page.Items[0].Actor.Name));
    }

    [Fact]
    public async Task Without_the_permission_or_without_login_the_route_refuses()
    {
        var (tenant, user) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var deal = await NewDealAsync(tenant, user);
        var path = $"/audit?entityType=deal&entityId={deal}";

        using var forbidden = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, path, user, tenant, "deals:read"), Ct);
        using var anonymous = await app.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Who_cannot_open_the_record_cannot_read_its_trail_and_another_company_sees_nothing()
    {
        var (tenant, user) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var hidden = await NewDealAsync(tenant, user, AuditApp.HiddenTitle);
        var visible = await NewDealAsync(tenant, user);

        using var refused = await app.Client.SendAsync(
            AuditApp.As(HttpMethod.Get, $"/audit?entityType=deal&entityId={hidden}", user, tenant, Read), Ct);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);

        using var other = await app.Client.SendAsync(
            AuditApp.As(HttpMethod.Get, $"/audit?entityType=deal&entityId={visible}", user, Guid.CreateVersion7(), Read), Ct);
        Assert.Empty((await other.Content.ReadFromJsonAsync<PagedResult<AuditEntryResponse>>(AuditApp.Json, Ct))!.Items);
    }

    [Fact]
    public async Task An_id_without_its_type_is_a_bad_request_and_the_company_trail_pages()
    {
        var (tenant, user) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await NewDealAsync(tenant, user);
        await NewDealAsync(tenant, user);
        await NewDealAsync(tenant, user);

        using var bad = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, "/audit?entityId=abc", user, tenant, Read), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        using var all = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, "/audit?operation=Created&pageSize=2", user, tenant, Read), Ct);
        var page = (await all.Content.ReadFromJsonAsync<PagedResult<AuditEntryResponse>>(AuditApp.Json, Ct))!;
        Assert.Equal((2, 3, 2), (page.Items.Count, page.TotalCount, page.TotalPages));
    }

    [Fact]
    public async Task The_sliced_trail_and_the_summary_come_through_their_routes_under_the_same_rules()
    {
        var (tenant, user) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await NewDealAsync(tenant, user);
        await NewDealAsync(tenant, user);
        await NewDealAsync(tenant, user);

        using var first = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, "/audit/trail?limit=2&parts=deal,document", user, tenant, Read), Ct);
        var slice = (await first.Content.ReadFromJsonAsync<AuditSlice>(AuditApp.Json, Ct))!;
        Assert.Equal(2, slice.Items.Count);
        Assert.NotNull(slice.Next);

        using var second = await app.Client.SendAsync(
            AuditApp.As(HttpMethod.Get, $"/audit/trail?limit=2&cursor={Uri.EscapeDataString(slice.Next)}", user, tenant, Read), Ct);
        var rest = (await second.Content.ReadFromJsonAsync<AuditSlice>(AuditApp.Json, Ct))!;
        Assert.Single(rest.Items);
        Assert.Null(rest.Next);

        using var summary = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, "/audit/summary", user, tenant, Read), Ct);
        Assert.Equal(3, (await summary.Content.ReadFromJsonAsync<AuditSummary>(AuditApp.Json, Ct))!.Total);

        using var bad = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, "/audit/trail?entityId=abc", user, tenant, Read), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        using var denied = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, "/audit/summary", user, tenant, string.Empty), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task A_deleted_record_comes_back_through_the_trail_only_for_who_may_and_only_once()
    {
        const string ReadAndWrite = Read + "," + AuditApp.RestorePermission;
        var (tenant, user) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var customer = Guid.CreateVersion7();
        using (var created = await app.Client.SendAsync(AuditApp.As(HttpMethod.Post, $"/customers/{customer}", user, tenant, string.Empty), Ct))
        using (var deleted = await app.Client.SendAsync(AuditApp.As(HttpMethod.Delete, $"/customers/{customer}", user, tenant, string.Empty), Ct))
        {
            Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (created.StatusCode, deleted.StatusCode));
        }

        Assert.False((await LatestAsync(tenant, user, customer, Read)).Restorable);
        Assert.True((await LatestAsync(tenant, user, customer, ReadAndWrite)).Restorable);

        var path = $"/audit/customer/{customer}/restore";
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(path, tenant, user, Read));
        Assert.Equal(HttpStatusCode.NotFound, await PostAsync($"/audit/deal/{customer}/restore", tenant, user, ReadAndWrite));
        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(path, Guid.CreateVersion7(), user, ReadAndWrite));
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(path, tenant, user, ReadAndWrite));

        // Voltou: a linha da exclusão continua na trilha, mas não oferece mais restaurar.
        using var response = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, $"/audit/trail?entityType=customer&entityId={customer}", user, tenant, ReadAndWrite), Ct);
        var trail = (await response.Content.ReadFromJsonAsync<AuditSlice>(AuditApp.Json, Ct))!.Items;
        Assert.Equal([AuditOperation.Restored, AuditOperation.Deleted, AuditOperation.Created], trail.Select(entry => entry.Operation));
        Assert.All(trail, entry => Assert.False(entry.Restorable));
        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(path, tenant, user, ReadAndWrite));
    }

    private async Task<AuditEntryResponse> LatestAsync(Guid tenant, Guid user, Guid customer, string permissions)
    {
        using var response = await app.Client.SendAsync(AuditApp.As(HttpMethod.Get, $"/audit/trail?entityType=customer&entityId={customer}", user, tenant, permissions), Ct);
        return (await response.Content.ReadFromJsonAsync<AuditSlice>(AuditApp.Json, Ct))!.Items[0];
    }

    private async Task<HttpStatusCode> PostAsync(string path, Guid tenant, Guid user, string permissions)
    {
        using var response = await app.Client.SendAsync(AuditApp.As(HttpMethod.Post, path, user, tenant, permissions), Ct);
        return response.StatusCode;
    }
}

/// <summary>
/// Um app mínimo com a auditoria ligada como um app liga (<c>AddFoundationAudit</c>, interceptor por último,
/// <c>MapFoundationAudit</c>) num Postgres de verdade. A sessão vem de <c>X-User</c>, <c>X-Tenant</c> e
/// <c>X-Permissions</c>.
/// </summary>
public sealed class AuditApp : IAsyncLifetime
{
    /// <summary>A venda com este título é a que quem lê não pode abrir (a regra de leitura do app).</summary>
    public const string HiddenTitle = "Reservada";

    public const string RestorePermission = "customers:delete";

    public static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private readonly AuditDatabase _database = new();
    private WebApplication? _app;

    public HttpClient Client
    {
        get
        {
            if (_app is null)
            {
                Assert.Skip("Sem Postgres para a rota da auditoria (Docker ou FOUNDATION_TEST_DATABASE).");
            }

            return _app.GetTestClient();
        }
    }

    public async ValueTask InitializeAsync()
    {
        await _database.InitializeAsync();
        if (_database.ConnectionStringOrNull is not { } connectionString)
        {
            return;
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

        var services = builder.Services;
        services.AddFoundationPersistence();
        services.AddFoundationAudit<TestDbContext>(options =>
        {
            options.ReadPermission = "audit:read";
            options.Entity<DealDocument>().Name("document").PartOf<Deal>(document => document.DealId);
        });
        services.AddDbContext<TestDbContext>((provider, options) => options
            .UseFoundationNpgsql(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<SoftDeleteInterceptor>(),
                provider.GetRequiredService<AuditInterceptor>()));
        services.AddAuditRestore<Customer>(RestorePermission, async (provider, id, cancellationToken) =>
        {
            var db = provider.GetRequiredService<TestDbContext>();
            var customer = await db.Customers.IgnoreQueryFilters(QueryFilters.DeletedOnly).SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
            if (customer is null)
            {
                return AuditRestoreErrors.NotRestorable;
            }

            db.Restore(customer);
            await db.SaveChangesAsync(cancellationToken);
            return Foundation.Domain.Result.Success();
        });
        services.AddScoped<IAuditAccess, HiddenDeals>();
        services.AddFoundationWeb();
        services.AddAuthentication(HeaderAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.SchemeName, null);
        services.AddScoped<ClaimsUserContext>();
        services.AddScoped<IUserContext>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<ClaimsUserContext>());
        services.AddSingleton<IPermissionEvaluator, ClaimPermissions>();

        _app = builder.Build();
        _app.UseFoundationWeb();
        _app.MapFoundationAudit();
        _app.MapPost("/deals/{id:guid}", async (Guid id, string title, TestDbContext db, CancellationToken cancellationToken) =>
        {
            var deal = new Deal(title) { Value = 500m };
            db.Entry(deal).Property(nameof(Deal.Id)).CurrentValue = id;
            db.Deals.Add(deal);
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();

        _app.MapPost("/customers/{id:guid}", async (Guid id, TestDbContext db, CancellationToken cancellationToken) =>
        {
            var customer = new Customer("Metalúrgica Silva");
            db.Entry(customer).Property(nameof(Customer.Id)).CurrentValue = id;
            db.Customers.Add(customer);
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();
        _app.MapDelete("/customers/{id:guid}", async (Guid id, TestDbContext db, CancellationToken cancellationToken) =>
        {
            db.Customers.Remove(await db.Customers.SingleAsync(item => item.Id == id, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();

        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Uma pessoa na tabela de usuários do app.</summary>
    public async Task<Guid> NewUserAsync(string name)
    {
        await using var scope = _app!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var email = $"{Guid.CreateVersion7():N}@example.com";
        var user = User.CreateFromExternal(new ExternalIdentityInfo("foundation", email, email, EmailVerified: true, name), email, emailVerified: true, DateTimeOffset.UtcNow);
        db.Add(user);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return user.Id;
    }

    public static HttpRequestMessage As(HttpMethod method, string path, Guid user, Guid tenant, string permissions)
    {
        var request = new HttpRequestMessage(method, path);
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

        NpgsqlConnection.ClearAllPools();
        await _database.DisposeAsync();
    }

    private sealed class HiddenDeals(TestDbContext db) : IAuditAccess
    {
        public async ValueTask<bool> CanReadAsync(string entityType, string entityId, CancellationToken cancellationToken) =>
            entityType != "deal"
            || !Guid.TryParse(entityId, out var id)
            || !await db.Deals.AnyAsync(deal => deal.Id == id && deal.Title == HiddenTitle, cancellationToken);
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
