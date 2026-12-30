using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Foundation.Application;
using Foundation.Persistence;

namespace Foundation.Audit.Tests;

/// <summary>O cuidado com a trilha: o tamanho, o prazo e a anonimização. Um banco só destas provas: a limpeza é de todas as empresas.</summary>
public sealed class AuditOperationTests(AuditDatabase database) : IClassFixture<AuditDatabase>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TenantContext NewTenant()
    {
        var tenant = new TenantContext();
        tenant.Set(Guid.CreateVersion7());
        return tenant;
    }

    private static AuditKeeper Keeper(TestDbContext db, int? days) =>
        new(db, Options.Create(new AuditMaintenanceOptions { RetentionDays = days }), new FakeTimeProvider(Now));

    private async Task<Deal> DealAtAsync(TenantContext tenant, DateTimeOffset at)
    {
        var deal = new Deal("Peças usinadas");
        await using var db = database.CreateContext(tenant, clock: new FakeTimeProvider(at));
        db.Deals.Add(deal);
        await db.SaveChangesAsync(Ct);
        return deal;
    }

    private async Task<IReadOnlyList<AuditEntryResponse>> TrailAsync(TenantContext tenant, string type, Guid id)
    {
        await using var db = database.CreateContext(tenant);
        return (await new AuditReader(db, tenant).ReadAsync(new AuditQuery(type, id.ToString()), null, 100, Ct)).Items;
    }

    [Fact]
    public async Task With_a_term_only_the_expired_lines_leave_from_every_company_and_without_one_nothing_does()
    {
        var (first, second) = (NewTenant(), NewTenant());
        var (old, other) = (await DealAtAsync(first, Now.AddDays(-91)), await DealAtAsync(second, Now.AddDays(-400)));
        var recent = await DealAtAsync(first, Now.AddDays(-89));

        // O worker não está em empresa nenhuma.
        await using var db = database.CreateContext(new TenantContext());
        Assert.Equal(0, await Keeper(db, days: null).PruneAsync(Ct));
        Assert.Single(await TrailAsync(first, "deal", old.Id));

        Assert.Equal(2, await Keeper(db, days: 90).PruneAsync(Ct));
        Assert.Empty(await TrailAsync(first, "deal", old.Id));
        Assert.Empty(await TrailAsync(second, "deal", other.Id));
        Assert.Single(await TrailAsync(first, "deal", recent.Id));
    }

    [Fact]
    public async Task The_size_counts_the_table_with_its_indexes()
    {
        await DealAtAsync(NewTenant(), Now);
        await using var db = database.CreateContext(new TenantContext());

        var size = await Keeper(db, days: null).MeasureAsync(Ct);

        Assert.NotNull(size);
        Assert.True(size.Bytes > 0);
    }

    [Fact]
    public async Task Anonymizing_a_record_takes_every_value_out_and_keeps_who_when_and_which_field()
    {
        var tenant = NewTenant();
        var seller = Guid.CreateVersion7();
        var customer = new Customer("Ana Souza") { Address = new Address { Street = "Rua das Flores", City = "Curitiba" } };
        var neighbor = new Customer("Bruno Lima");
        await using (var db = database.CreateContext(tenant, new TestActor { UserId = seller }))
        {
            db.Customers.AddRange(customer, neighbor);
            db.Comments.Add(new Comment($"customer/{customer.Id}", "Ana prefere ligação à tarde"));
            await db.SaveChangesAsync(Ct);
            customer.Name = "Ana Souza Lima";
            await db.SaveChangesAsync(Ct);
            var trail = NewTrail(db, tenant, seller);
            trail.Record<Customer>("customer.exported", customer.Id, "Ana pediu", new { to = "ana@example.com" });
            await db.SaveChangesAsync(Ct);
        }

        // O que a própria pessoa fez, quando ela também entra no app.
        await using (var db = database.CreateContext(tenant, new TestActor { UserId = customer.Id }, names: new TestNames(new() { [customer.Id] = "Ana Souza" })))
        {
            db.Deals.Add(new Deal("Pedido pelo portal"));
            await db.SaveChangesAsync(Ct);
        }

        var before = await TrailAsync(tenant, "customer", customer.Id);
        Assert.Contains(before, entry => entry.EntityLabel == "Ana Souza Lima");

        await using (var db = database.CreateContext(tenant, new TestActor { UserId = seller }))
        {
            var changed = await Anonymizer(db, tenant, seller)
                .AnonymizeAsync<Customer>(customer.Id, Ct);
            Assert.Equal(before.Count, changed);
        }

        var after = await TrailAsync(tenant, "customer", customer.Id);
        Assert.Equal(AuditAnonymizer.Action, after[0].Action);
        Assert.Equal(seller, after[0].Actor.Id);
        Assert.Equal(before.Select(entry => (entry.Id, entry.OccurredAt, entry.Operation, entry.Actor.Id)), after.Skip(1).Select(entry => (entry.Id, entry.OccurredAt, entry.Operation, entry.Actor.Id)));
        Assert.All(after, entry => Assert.Equal((null, null, null), (entry.EntityLabel, entry.Reason, entry.Details?.GetRawText())));
        Assert.All(after.SelectMany(entry => entry.Changes), change => Assert.True(change.Masked && change.Before is null && change.After is null));
        // De um caminho fica só o campo: o resto pode ser o nome de um item.
        var created = after.Single(entry => entry.EntityType == "customer" && entry.Operation == AuditOperation.Created);
        Assert.Equal(["Address", "Name"], created.Changes.Select(change => change.Field).Order());

        await using var check = database.CreateContext(tenant);
        var stored = await check.AuditEntries.AsNoTracking().Where(entry => entry.TenantId == tenant.TenantId).ToListAsync(Ct);
        Assert.DoesNotContain(stored.Select(entry => entry.Changes + entry.EntityLabel + entry.Details + entry.Reason + entry.ActorName), text => text.Contains("Ana", StringComparison.Ordinal) || text.Contains("Flores", StringComparison.Ordinal));
        Assert.Equal("Bruno Lima", Assert.Single(await TrailAsync(tenant, "customer", neighbor.Id)).EntityLabel);
    }

    [Fact]
    public async Task Anonymizing_joins_the_transaction_of_who_called_and_never_reaches_another_company()
    {
        var (tenant, other) = (NewTenant(), NewTenant());
        var customer = new Customer("Ana Souza");
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Add(customer);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateContext(other))
        {
            Assert.Equal(0, await Anonymizer(db, other).AnonymizeAsync<Customer>(customer.Id, Ct));
        }

        await using (var db = database.CreateContext(tenant))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            Assert.Equal(1, await Anonymizer(db, tenant).AnonymizeAsync<Customer>(customer.Id, Ct));
            await transaction.RollbackAsync(Ct);
        }

        Assert.Equal("Ana Souza", Assert.Single(await TrailAsync(tenant, "customer", customer.Id)).EntityLabel);
    }

    [Fact]
    public async Task Erasing_takes_the_record_and_what_went_with_it_out_of_the_database_and_out_of_the_trail()
    {
        var tenant = NewTenant();
        var customer = new Customer("Ana Souza");
        var gone = new Deal("Reforma da casa da Ana") { CustomerId = customer.Id };
        var kept = new Deal("Peças da fábrica") { CustomerId = customer.Id };
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Add(customer);
            await db.SaveChangesAsync(Ct);
            db.Deals.AddRange(gone, kept);
            await db.SaveChangesAsync(Ct);
            db.Deals.Remove(gone);
            kept.CustomerId = null;
            await db.SaveChangesAsync(Ct);
            await Assert.ThrowsAsync<InvalidOperationException>(() => Anonymizer(db, tenant).EraseAsync(customer, [], Ct));
            db.Customers.Remove(customer);
            await db.SaveChangesAsync(Ct);
        }

        var deletions = new SoftDeleteScope();
        await using (var db = database.CreateContext(tenant, deletions: deletions))
        {
            var deleted = await db.Customers.IgnoreQueryFilters(QueryFilters.DeletedOnly).SingleAsync(item => item.Id == customer.Id, Ct);
            // Criada, excluída e apagada de vez, mais a criação e a exclusão da venda que saiu com ela.
            Assert.Equal(5, await Anonymizer(db, tenant, deletions: deletions).EraseAsync(deleted, [typeof(Deal)], Ct));
        }

        await using var check = database.CreateContext(tenant);
        Assert.False(await check.Customers.IgnoreQueryFilters().AnyAsync(item => item.Id == customer.Id, Ct));
        Assert.All(await TrailAsync(tenant, "deal", gone.Id), entry => Assert.Null(entry.EntityLabel));
        Assert.All(await TrailAsync(tenant, "deal", kept.Id), entry => Assert.Equal("Peças da fábrica", entry.EntityLabel));
        Assert.Equal(AuditAnonymizer.Action, (await TrailAsync(tenant, "customer", customer.Id))[0].Action);
    }

    private static AuditAnonymizer Anonymizer(TestDbContext db, TenantContext tenant, Guid? user = null, SoftDeleteScope? deletions = null) =>
        new(db, new AuditModel(Settings), NewTrail(db, tenant, user), tenant, deletions ?? new SoftDeleteScope());

    private static readonly IOptions<AuditOptions> Settings = Options.Create(AuditDatabase.AppOptions());

    private static AuditTrail NewTrail(TestDbContext db, TenantContext tenant, Guid? user) =>
        new(db, Settings, new AuditScope(), new CurrentActorAuditProvider(new TestActor { UserId = user }), tenant, TimeProvider.System, new AuditModel(Settings));
}
