using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Foundation.Application;

namespace Foundation.Persistence.Tests;

/// <summary>O isolamento entre empresas (leitura e escrita) e os carimbos, contra o Postgres.</summary>
public sealed class TenancyTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> NewCompanyAsync()
    {
        var id = Guid.CreateVersion7();
        await using var db = database.CreateContext(new TenantContext());
        db.Companies.Add(new Company(id, $"Empresa {id:N}"));
        await db.SaveChangesAsync(Ct);
        return id;
    }

    private static TenantContext Tenant(Guid id)
    {
        var tenant = new TenantContext();
        tenant.Set(id);
        return tenant;
    }

    [Fact]
    public async Task A_query_sees_only_the_scope_company_and_nothing_without_one()
    {
        var (first, second) = (await NewCompanyAsync(), await NewCompanyAsync());
        await using (var db = database.CreateContext(Tenant(first)))
        {
            db.Orders.Add(Order.Place("A-1"));
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateContext(Tenant(second)))
        {
            db.Orders.Add(Order.Place("B-1"));
            await db.SaveChangesAsync(Ct);
        }

        await using var firstScope = database.CreateContext(Tenant(first));
        Assert.Equal(["A-1"], await firstScope.Orders.Select(order => order.Number).ToListAsync(Ct));

        await using var noScope = database.CreateContext(new TenantContext());
        Assert.Empty(await noScope.Orders.ToListAsync(Ct));
        Assert.Contains("B-1", await noScope.Orders.IgnoreQueryFilters(QueryFilters.TenantOnly).Select(order => order.Number).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_filter_reads_the_company_at_query_time_not_when_the_model_was_built()
    {
        var company = await NewCompanyAsync();
        await using (var db = database.CreateContext(Tenant(company)))
        {
            db.Orders.Add(Order.Place("T-1"));
            await db.SaveChangesAsync(Ct);
        }

        var tenant = new TenantContext();
        await using var late = database.CreateContext(tenant);
        Assert.Empty(await late.Orders.ToListAsync(Ct));

        tenant.Set(company);
        Assert.Single(await late.Orders.ToListAsync(Ct));
    }

    [Fact]
    public async Task Saving_fills_the_company_and_stamps_who_and_when()
    {
        var company = await NewCompanyAsync();
        var user = Guid.CreateVersion7();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 20, 12, 0, 0, TimeSpan.Zero));

        await using (var db = database.CreateContext(Tenant(company), new TestActor { UserId = user }, clock))
        {
            db.Orders.Add(Order.Place("C-1"));
            db.Notes.Add(new OrderNote("ligar amanhã"));
            await db.SaveChangesAsync(Ct);
        }

        await using var read = database.CreateContext(Tenant(company));
        var order = await read.Orders.SingleAsync(Ct);
        Assert.Equal(company, order.TenantId);
        Assert.Equal(clock.GetUtcNow(), order.CreatedAt);
        Assert.Equal(user, order.CreatedBy);
        Assert.Equal(user, order.UpdatedBy);
        var note = await read.Notes.SingleAsync(Ct);
        Assert.Equal(user, note.ActorId);
    }

    [Fact]
    public async Task An_update_keeps_the_creation_and_moves_the_update_stamp()
    {
        var company = await NewCompanyAsync();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 20, 12, 0, 0, TimeSpan.Zero));
        var (creator, editor) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        await using (var db = database.CreateContext(Tenant(company), new TestActor { UserId = creator }, clock))
        {
            db.Orders.Add(Order.Place("U-1"));
            await db.SaveChangesAsync(Ct);
        }

        var created = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromHours(1));
        await using (var db = database.CreateContext(Tenant(company), new TestActor { UserId = editor }, clock))
        {
            (await db.Orders.SingleAsync(Ct)).Rename("U-2");
            await db.SaveChangesAsync(Ct);
        }

        await using var read = database.CreateContext(Tenant(company));
        var order = await read.Orders.SingleAsync(Ct);
        Assert.Equal((created, creator), (order.CreatedAt, order.CreatedBy));
        Assert.Equal((clock.GetUtcNow(), editor), (order.UpdatedAt, order.UpdatedBy));
    }

    [Fact]
    public async Task Writing_without_a_company_in_scope_is_refused()
    {
        await using var db = database.CreateContext(new TenantContext());
        db.Orders.Add(Order.Place("X-1"));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        Assert.Contains("não tem empresa", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writing_data_of_another_company_or_moving_it_is_refused()
    {
        var (first, second) = (await NewCompanyAsync(), await NewCompanyAsync());
        await using (var db = database.CreateContext(Tenant(first)))
        {
            db.Orders.Add(Order.Place("M-1"));
            await db.SaveChangesAsync(Ct);
        }

        await using (var other = database.CreateContext(Tenant(second)))
        {
            var foreign = await other.Orders.IgnoreQueryFilters(QueryFilters.TenantOnly).SingleAsync(order => order.Number == "M-1", Ct);
            foreign.Rename("M-2");
            await Assert.ThrowsAsync<InvalidOperationException>(() => other.SaveChangesAsync(Ct));
        }

        await using var same = database.CreateContext(Tenant(first));
        (await same.Orders.SingleAsync(Ct)).MoveTo(second);
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => same.SaveChangesAsync(Ct));
        Assert.Contains("não pode mudar de empresa", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_duplicate_is_reported_as_a_unique_violation()
    {
        var company = await NewCompanyAsync();
        await using var db = database.CreateContext(Tenant(company));
        db.Orders.Add(Order.Place("D-1"));
        await db.SaveChangesAsync(Ct);
        db.Orders.Add(Order.Place("D-1"));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        Assert.True(DatabaseErrors.IsUniqueViolation(failure));
        Assert.False(DatabaseErrors.IsConcurrencyConflict(failure));
    }

    [Fact]
    public void The_scope_company_cannot_be_empty_or_switched()
    {
        var tenant = new TenantContext();
        Assert.Throws<ArgumentException>(() => tenant.Set(Guid.Empty));

        var company = Guid.CreateVersion7();
        tenant.Set(company);
        tenant.Set(company);
        Assert.Throws<InvalidOperationException>(() => tenant.Set(Guid.CreateVersion7()));
    }
}
