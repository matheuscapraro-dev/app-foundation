using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Foundation.Contracts;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Messaging;

namespace Foundation.References.Tests;

/// <summary>
/// O que sai na outbox quando um registro citável muda: o fato certo, no assunto com o nome do app,
/// com a organização no envelope; nada quando a empresa ainda não tem organização ou quando está desligado.
/// </summary>
public sealed class ReferenceOutboxTests
{
    private static readonly Guid Linked = Guid.CreateVersion7();
    private static readonly Guid Unlinked = Guid.CreateVersion7();
    private static readonly FakeTimeProvider Clock = new(new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_or_changed_record_is_told_with_its_summary_and_organization()
    {
        await using var scope = Build(enabled: true);
        var db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
        var order = new Order(Linked, "Pedido 42");
        db.Orders.Add(order);
        await db.SaveChangesAsync(Ct);

        var entry = Assert.Single(await db.Set<OutboxEntry>().ToListAsync(Ct));
        Assert.Equal("foundation.refs.entity.changed.v1.exemplo", entry.Subject);
        var message = CloudEvent.Parse(System.Text.Encoding.UTF8.GetBytes(entry.Payload));
        Assert.Equal(("org-1", Linked, $"exemplo/order/{order.Id}"), (message.OrganizationId, message.TenantId, message.Subject));
        var data = message.Data;
        Assert.Equal($"exemplo/order/{order.Id}", data.GetProperty("ref").GetString());
        Assert.Equal("Pedido 42", data.GetProperty("title").GetString());
        Assert.Equal($"/orders/{order.Id}", data.GetProperty("url").GetString());
        Assert.Equal(Clock.GetUtcNow().ToUnixTimeMilliseconds(), data.GetProperty("version").GetInt64());

        order.Rename(new string('x', 400));
        await db.SaveChangesAsync(Ct);
        var renamed = (await db.Set<OutboxEntry>().ToListAsync(Ct)).Single(candidate => candidate.Id != entry.Id);
        Assert.Equal(300, JsonDocument.Parse(renamed.Payload).RootElement.GetProperty("data").GetProperty("title").GetString()!.Length);
    }

    [Fact]
    public async Task A_deleted_or_gone_record_is_told_as_deleted()
    {
        await using var scope = Build(enabled: true);
        var db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
        var kept = new Order(Linked, "Fica");
        var removed = new Order(Linked, "Sai");
        db.Orders.AddRange(kept, removed);
        await db.SaveChangesAsync(Ct);
        db.Set<OutboxEntry>().RemoveRange(db.Set<OutboxEntry>());

        db.Orders.Remove(removed);
        kept.Archive();
        await db.SaveChangesAsync(Ct);

        var entries = await db.Set<OutboxEntry>().ToListAsync(Ct);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry => Assert.Equal("foundation.refs.entity.deleted.v1.exemplo", entry.Subject));
    }

    [Fact]
    public async Task Nothing_is_told_for_a_company_without_organization_or_when_turned_off()
    {
        await using (var scope = Build(enabled: true))
        {
            var db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.Orders.Add(new Order(Unlinked, "Empresa sem organização"));
            await db.SaveChangesAsync(Ct);
            Assert.Empty(await db.Set<OutboxEntry>().ToListAsync(Ct));
        }

        await using (var scope = Build(enabled: false))
        {
            var db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.Orders.Add(new Order(Linked, "Desligado"));
            await db.SaveChangesAsync(Ct);
            Assert.Empty(await db.Set<OutboxEntry>().ToListAsync(Ct));
        }
    }

    [Fact]
    public void A_type_outside_the_reference_format_is_refused_at_registration()
    {
        var services = new ServiceCollection();
        services.AddFoundationReferences().Describe<BadDescriptor>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.Throws<ArgumentException>(() => scope.ServiceProvider.GetRequiredService<ReferenceRegistry>());
    }

    private static AsyncServiceScope Build(bool enabled)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["References:Enabled"] = enabled ? "true" : "false" })
            .Build());
        services.AddSingleton<TimeProvider>(Clock);
        services.Configure<MessagingOptions>(options => options.App = "exemplo");
        services.AddSingleton<ITenantOrganizations, Organizations>();
        services.AddFoundationReferences().Describe<OrderReference>();
        var database = Guid.NewGuid().ToString();
        services.AddDbContext<OrdersContext>((provider, options) => options
            .UseInMemoryDatabase(database)
            .AddInterceptors(provider.GetRequiredService<ReferenceOutboxInterceptor>()));
        return services.BuildServiceProvider().CreateAsyncScope();
    }

    private sealed class Organizations : ITenantOrganizations
    {
        public ValueTask<string?> OrganizationOfAsync(Guid tenantId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(tenantId == Linked ? "org-1" : null);

        public ValueTask<Guid?> TenantOfAsync(string organizationId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(organizationId == "org-1" ? Linked : (Guid?)null);
    }
}

public sealed class Order : AggregateRoot, ITenantOwned
{
    private Order()
    {
    }

    public Order(Guid tenantId, string title)
    {
        TenantId = tenantId;
        Title = title;
    }

    public Guid TenantId { get; private set; }

    public string Title { get; private set; } = null!;

    public bool Archived { get; private set; }

    public void Rename(string title) => Title = title;

    public void Archive() => Archived = true;
}

public sealed class OrderReference : ReferenceDescriptor<Order>
{
    public override string Type => "order";

    public override ValueTask<ReferenceView> DescribeAsync(Order entity, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new ReferenceView(entity.Title, "Cliente de exemplo", "Aberto", $"/orders/{entity.Id}"));

    public override bool IsGone(Order entity) => entity.Archived;
}

public sealed class BadDescriptor : ReferenceDescriptor<Order>
{
    public override string Type => "Ordem de Produção";

    public override ValueTask<ReferenceView> DescribeAsync(Order entity, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

public sealed class OrdersContext(DbContextOptions<OrdersContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>().Ignore(order => order.DomainEvents);
        modelBuilder.AddMessagingTables();
    }
}
