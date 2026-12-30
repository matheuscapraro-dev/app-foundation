using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Persistence.Tests;

/// <summary>A empresa do modelo de prova (alvo da chave estrangeira das entidades da empresa).</summary>
public sealed class Company : Entity
{
    public Company(Guid id, string name)
    {
        Id = id;
        Name = name;
    }

    public string Name { get; private set; }
}

[DomainEvent("order.placed")]
public sealed record OrderPlaced(Guid OrderId, string Number) : IDomainEvent;

[DomainEvent("order.renamed")]
public sealed record OrderRenamed(Guid OrderId, string Number) : IDomainEvent;

public sealed class Order : AggregateRoot, ITenantOwned, IAuditable
{
    private Order(string number) => Number = number;

    public Guid TenantId { get; private set; }

    public string Number { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public static Order Place(string number)
    {
        var order = new Order(number);
        order.Raise(new OrderPlaced(order.Id, number));
        return order;
    }

    public void Rename(string number)
    {
        Number = number;
        Raise(new OrderRenamed(Id, number));
    }

    /// <summary>Só para provar que a barreira de escrita recusa a troca.</summary>
    public void MoveTo(Guid tenantId) => TenantId = tenantId;
}

public sealed class OrderNote : Entity, ITenantOwned, IActorStamped
{
    public OrderNote(string text) => Text = text;

    public Guid TenantId { get; private set; }

    public Guid? ActorId { get; private set; }

    public string Text { get; private set; }
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext)
{
    public const string OutboxChannel = "test_outbox";

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderNote> Notes => Set<OrderNote>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override Type? TenantEntityType => typeof(Company);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>().HasIndex(order => new { order.TenantId, order.Number }).IsUnique();
        modelBuilder.Entity<OrderNote>();
        modelBuilder.AddDomainEventOutbox();
        base.OnModelCreating(modelBuilder);
    }
}

public sealed class TestActor : ICurrentActor
{
    public Guid? UserId { get; set; }
}
