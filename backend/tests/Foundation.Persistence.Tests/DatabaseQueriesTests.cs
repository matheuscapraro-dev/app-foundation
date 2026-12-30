using Microsoft.EntityFrameworkCore;
using Foundation.Persistence.Diagnostics;

namespace Foundation.Persistence.Tests;

/// <summary>A contagem de comandos por unidade de trabalho, contra o Postgres.</summary>
public sealed class DatabaseQueriesTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_command_of_the_unit_is_counted_and_timed()
    {
        await using var db = database.CreateContext(new TenantContext());
        using var unit = DatabaseQueries.Begin();

        db.Companies.Add(new Company(Guid.CreateVersion7(), "Contada"));
        await db.SaveChangesAsync(Ct);
        await db.Companies.CountAsync(Ct);
        await db.Companies.AsNoTracking().ToListAsync(Ct);

        Assert.Equal(3, unit.Queries.Count);
        Assert.True(unit.Queries.Elapsed > TimeSpan.Zero);
    }

    [Fact]
    public async Task A_query_per_item_shows_up_as_n_plus_one()
    {
        await using var db = database.CreateContext(new TenantContext());
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.CreateVersion7()).ToList();
        db.Companies.AddRange(ids.Select(id => new Company(id, $"Item {id:N}")));
        await db.SaveChangesAsync(Ct);

        using var unit = DatabaseQueries.Begin();
        foreach (var id in ids)
        {
            await db.Companies.AsNoTracking().SingleAsync(company => company.Id == id, Ct);
        }

        Assert.Equal(5, unit.Queries.Count);
    }

    [Fact]
    public async Task Outside_a_unit_nothing_is_counted_and_an_inner_unit_counts_only_its_own()
    {
        await using var db = database.CreateContext(new TenantContext());
        await db.Companies.CountAsync(Ct);
        Assert.Null(DatabaseQueries.Current);

        using var outer = DatabaseQueries.Begin();
        await db.Companies.CountAsync(Ct);
        using (var inner = DatabaseQueries.Begin())
        {
            await db.Companies.CountAsync(Ct);
            await db.Companies.CountAsync(Ct);
            Assert.Equal(2, inner.Queries.Count);
        }

        await db.Companies.CountAsync(Ct);
        Assert.Same(outer.Queries, DatabaseQueries.Current);
        Assert.Equal(2, outer.Queries.Count);
    }
}
