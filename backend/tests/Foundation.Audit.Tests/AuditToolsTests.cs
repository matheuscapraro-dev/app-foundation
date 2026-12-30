using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using Foundation.Audit.AspNetCore;
using Foundation.Identity;
using Foundation.Mcp;
using Foundation.Persistence;

namespace Foundation.Audit.Tests;

/// <summary>As ferramentas da auditoria no <c>/mcp</c>: permissão, regra de leitura do registro e a resposta enxuta.</summary>
public sealed class AuditToolsTests(AuditDatabase database) : IClassFixture<AuditDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TenantContext _tenant = NewTenant();

    private static TenantContext NewTenant()
    {
        var tenant = new TenantContext();
        tenant.Set(Guid.CreateVersion7());
        return tenant;
    }

    private static AuditTools Tools(TestDbContext db, TenantContext tenant, Role role = Role.Manager, IAuditAccess? access = null)
    {
        var services = new ServiceCollection();
        if (access is not null)
        {
            services.AddSingleton(access);
        }

        var options = AuditDatabase.AppOptions();
        options.ReadPermission = "audit:read";
        return new AuditTools(
            new AuditReader(db, tenant), new Person(role), new OnlyManagers(), Options.Create(options), Options.Create(new McpOptions()), services.BuildServiceProvider());
    }

    private async Task<Deal> ChangedDealAsync(Guid seller)
    {
        var deal = new Deal("Peças usinadas") { Value = 10_000m };
        await using var db = database.CreateContext(_tenant, new TestActor { UserId = seller }, names: new TestNames(new() { [seller] = "Bia Vendas" }));
        db.Deals.Add(deal);
        await db.SaveChangesAsync(Ct);
        deal.Value = 11_000m;
        deal.Notes = new string('a', 1_000);
        deal.Pin = "1234";
        await db.SaveChangesAsync(Ct);
        return deal;
    }

    [Fact]
    public async Task The_agent_reads_who_changed_the_value_from_what_to_what()
    {
        var deal = await ChangedDealAsync(Guid.CreateVersion7());
        await using var db = database.CreateContext(_tenant);

        var trail = await Tools(db, _tenant).ListTrailAsync("deal", deal.Id.ToString(), field: "Value", operation: AuditOperation.Updated, cancellationToken: Ct);

        var entry = Assert.Single(trail.Items);
        Assert.Equal(("Bia Vendas", "Peças usinadas", null), (entry.Who, entry.Record, entry.PartOf));
        var value = entry.Changes.Single(change => change.Field == "Value");
        Assert.Equal((10_000m, 11_000m), (Number(value.Before), Number(value.After)));
        // Texto comprido é cortado; segredo diz só que mudou.
        Assert.Equal(AuditTools.MaxValueLength + 1, entry.Changes.Single(change => change.Field == "Notes").After!.Length);
        Assert.Equal(new AuditToolChange("Pin", null, null, true), entry.Changes.Single(change => change.Field == "Pin"));

        static decimal Number(string? text) => decimal.Parse(text!, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task The_summary_gives_the_names_and_the_people_to_ask_about_and_the_list_pages()
    {
        var seller = Guid.CreateVersion7();
        await ChangedDealAsync(seller);
        await using var db = database.CreateContext(_tenant);
        var tools = Tools(db, _tenant);

        var summary = await tools.SummarizeAsync(cancellationToken: Ct);
        Assert.Equal((2, "deal", new AuditToolActor("Bia Vendas", seller, 2)), (summary.Total, Assert.Single(summary.Types).EntityType, Assert.Single(summary.People)));

        var first = await tools.ListTrailAsync(limit: 1, cancellationToken: Ct);
        var second = await tools.ListTrailAsync(limit: 1, cursor: first.Next, cancellationToken: Ct);
        Assert.Equal((AuditOperation.Updated, AuditOperation.Created, null), (Assert.Single(first.Items).Operation, Assert.Single(second.Items).Operation, second.Next));
    }

    [Fact]
    public async Task Without_the_permission_or_the_right_to_open_the_record_nothing_comes()
    {
        var deal = await ChangedDealAsync(Guid.CreateVersion7());
        await using var db = database.CreateContext(_tenant);

        await Assert.ThrowsAsync<McpException>(() => Tools(db, _tenant, Role.Agent).ListTrailAsync(cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => Tools(db, _tenant, Role.Agent).SummarizeAsync(cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => Tools(db, _tenant).ListTrailAsync(entityId: deal.Id.ToString(), cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => Tools(db, _tenant, access: new Closed()).ListTrailAsync("deal", deal.Id.ToString(), cancellationToken: Ct));
    }

    [Theory]
    [InlineData("person", "Ana", null, "Ana")]
    [InlineData("agent", "Ana", "Assistente", "Assistente, a pedido de Ana")]
    [InlineData("integration", null, "quotes", "quotes")]
    [InlineData("system", "Ana", null, "automático, após ação de Ana")]
    [InlineData("system", null, null, "sistema")]
    public void Who_did_it_reads_as_a_sentence(string kind, string? name, string? origin, string expected) =>
        Assert.Equal(expected, AuditTools.Who(new AuditActorResponse(kind, name is null ? null : Guid.CreateVersion7(), name, origin)));

    private sealed class Closed : IAuditAccess
    {
        public ValueTask<bool> CanReadAsync(string entityType, string entityId, CancellationToken cancellationToken) => new(false);
    }

    private sealed class OnlyManagers : IRolePermissions
    {
        public IReadOnlySet<string> For(Role role) => role == Role.Manager ? new HashSet<string> { "audit:read" } : new HashSet<string>();
    }

    private sealed class Person(Role role) : ISessionUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId { get; } = Guid.CreateVersion7();

        public Guid? TenantId => null;

        public Guid? SessionId => null;

        public Role? Role => role;

        public DateTimeOffset? AuthenticatedAt => null;
    }
}
