using Microsoft.EntityFrameworkCore;
using Foundation.Application.Paging;

namespace Foundation.Application.Tests;

public sealed class PagingTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class Db(DbContextOptions<Db> options) : DbContext(options)
    {
        public DbSet<Row> Rows => Set<Row>();
    }

    [Theory]
    [InlineData(0, 25, 0)]
    [InlineData(25, 25, 1)]
    [InlineData(26, 25, 2)]
    [InlineData(10, 0, 0)]
    public void Total_pages_rounds_up(int totalCount, int pageSize, int expected) =>
        Assert.Equal(expected, PagedResult<int>.Create([], 1, pageSize, totalCount).TotalPages);

    [Fact]
    public async Task A_page_brings_its_slice_and_the_total()
    {
        var options = new DbContextOptionsBuilder<Db>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new Db(options);
        db.Rows.AddRange(Enumerable.Range(1, 7).Select(id => new Row { Id = id }));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var page = await db.Rows.OrderBy(row => row.Id).Select(row => row.Id)
            .ToPagedResultAsync(2, 3, TestContext.Current.CancellationToken);

        Assert.Equal([4, 5, 6], page.Items);
        Assert.Equal(7, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
    }
}
