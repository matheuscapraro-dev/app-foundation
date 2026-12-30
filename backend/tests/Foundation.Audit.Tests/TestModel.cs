using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Identity;
using Foundation.Persistence;
using Testcontainers.PostgreSql;

namespace Foundation.Audit.Tests;

public enum DealStatus
{
    Open,
    Won,
}

/// <summary>Valor composto de um só (a mudança é do dono, campo a campo).</summary>
public sealed class Address
{
    public string Street { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;
}

/// <summary>Linha de uma lista do dono (a mudança é do dono, a linha inteira).</summary>
public sealed class DealItem
{
    public string Name { get; set; } = string.Empty;

    public int Quantity { get; set; }
}

/// <summary>Linha de uma tabela guardada dentro de um valor composto.</summary>
public sealed record PriceRow(string Material, decimal Price);

/// <summary>Um valor composto guardado inteiro numa coluna <c>jsonb</c>, como a tabela de preços de um app.</summary>
public sealed record DealTerms(decimal Margin, DealFreight Freight, IReadOnlyList<PriceRow> Prices, IReadOnlyDictionary<string, double> Options);

public sealed record DealFreight(string Mode, int Days);

/// <summary>Um item de lista com nome e com outra lista dentro, como as etapas de um fluxo de produção.</summary>
public sealed record RouteStage(string Name, int Days, IReadOnlyList<RouteStage> Steps);

public sealed class Deal : AggregateRoot, ITenantOwned, IAuditable
{
    public Deal(string title) => Title = title;

    public Guid TenantId { get; private set; }

    public string Title { get; set; }

    public decimal? Value { get; set; }

    public Guid? OwnerId { get; set; }

    /// <summary>De quem é a venda: aponta para outro registro, com chave estrangeira no modelo.</summary>
    public Guid? CustomerId { get; set; }

    public DealStatus Status { get; set; }

    /// <summary>Sensível pelo nome: a trilha diz que mudou, sem o valor.</summary>
    public string? ApiToken { get; set; }

    [AuditMasked]
    public string? Pin { get; set; }

    public string? Notes { get; set; }

    [NotAudited]
    public int Views { get; set; }

    public Address? Address { get; set; }

    public DealTerms? Terms { get; set; }

    /// <summary>Uma lista de itens com nome guardada em <c>jsonb</c>.</summary>
    public IReadOnlyList<RouteStage>? Route { get; set; }

    public List<DealItem> Items { get; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }
}

public sealed class DealDocument : Entity, ITenantOwned
{
    public DealDocument(Guid dealId, string name)
    {
        DealId = dealId;
        Name = name;
    }

    public Guid TenantId { get; private set; }

    public Guid DealId { get; private set; }

    public string Name { get; set; }
}

/// <summary>Uma parte de uma parte: a página, do documento, da venda.</summary>
public sealed class DocumentPage : Entity, ITenantOwned
{
    public DocumentPage(Guid documentId, string title)
    {
        DocumentId = documentId;
        Title = title;
    }

    public Guid TenantId { get; private set; }

    public Guid DocumentId { get; private set; }

    public string Title { get; set; }
}

/// <summary>Um registro sem nome próprio, que só aponta para outro (como o anexo aponta para o arquivo).</summary>
public sealed class DealContact : Entity, ITenantOwned
{
    public DealContact(Guid dealId, Guid customerId)
    {
        DealId = dealId;
        CustomerId = customerId;
    }

    public Guid TenantId { get; private set; }

    public Guid DealId { get; private set; }

    public Guid CustomerId { get; private set; }

    /// <summary>Quem indicou, sem chave estrangeira: só o app sabe que é um cliente.</summary>
    public Guid? ReferredBy { get; set; }
}

/// <summary>Uma linha que só liga dois registros: a chave dela são os dois (a etiqueta posta no negócio).</summary>
public sealed class DealFollower : ITenantOwned
{
    public DealFollower(Guid dealId, Guid customerId)
    {
        DealId = dealId;
        CustomerId = customerId;
    }

    public Guid TenantId { get; private set; }

    public Guid DealId { get; private set; }

    public Guid CustomerId { get; private set; }
}

/// <summary>Registro com exclusão lógica: remover marca, a linha fica e dá para restaurar.</summary>
public sealed class Customer : AggregateRoot, ITenantOwned, ISoftDeletable
{
    public Customer(string name) => Name = name;

    public Guid TenantId { get; private set; }

    public string Name { get; set; }

    public Address? Address { get; set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }
}

[NotAudited]
public sealed class QueueItem : Entity, ITenantOwned
{
    public QueueItem(string payload) => Payload = payload;

    public Guid TenantId { get; private set; }

    public string Payload { get; set; }
}

/// <summary>Guarda a quem pertence como uma referência em texto, e pode ser de tipos diferentes (como a nota da plataforma).</summary>
public sealed class Comment : Entity, ITenantOwned
{
    public Comment(string target, string body)
    {
        Target = target;
        Body = body;
    }

    public Guid TenantId { get; private set; }

    public string Target { get; private set; }

    public string Body { get; set; }
}

/// <summary>Fora da trilha pelas opções do app, não por atributo.</summary>
public sealed class Projection : Entity, ITenantOwned
{
    public Projection(string text) => Text = text;

    public Guid TenantId { get; private set; }

    public string Text { get; set; }
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), IAuditDbContext
{
    public DbSet<Deal> Deals => Set<Deal>();

    public DbSet<DealDocument> Documents => Set<DealDocument>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<DealContact> Contacts => Set<DealContact>();

    public DbSet<DealFollower> Followers => Set<DealFollower>();

    public DbSet<Comment> Comments => Set<Comment>();

    public DbSet<QueueItem> Queue => Set<QueueItem>();

    public DbSet<Projection> Projections => Set<Projection>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Deal>(builder =>
        {
            builder.OwnsOne(deal => deal.Address);
            builder.OwnsMany(deal => deal.Items);
            builder.Property(deal => deal.Route).HasColumnType("jsonb").HasConversion(
                route => System.Text.Json.JsonSerializer.Serialize(route, System.Text.Json.JsonSerializerOptions.Web),
                json => System.Text.Json.JsonSerializer.Deserialize<List<RouteStage>>(json, System.Text.Json.JsonSerializerOptions.Web),
                new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<IReadOnlyList<RouteStage>?>(
                    (left, right) => ReferenceEquals(left, right),
                    route => route == null ? 0 : route.Count));
            builder.Property(deal => deal.Terms).HasColumnType("jsonb").HasConversion(
                terms => System.Text.Json.JsonSerializer.Serialize(terms, System.Text.Json.JsonSerializerOptions.Web),
                json => System.Text.Json.JsonSerializer.Deserialize<DealTerms>(json, System.Text.Json.JsonSerializerOptions.Web),
                new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<DealTerms?>(
                    (left, right) => System.Text.Json.JsonSerializer.Serialize(left, System.Text.Json.JsonSerializerOptions.Web) == System.Text.Json.JsonSerializer.Serialize(right, System.Text.Json.JsonSerializerOptions.Web),
                    terms => System.Text.Json.JsonSerializer.Serialize(terms, System.Text.Json.JsonSerializerOptions.Web).GetHashCode(StringComparison.Ordinal),
                    terms => terms));
            builder.HasOne<Customer>().WithMany().HasForeignKey(deal => deal.CustomerId);
        });
        modelBuilder.Entity<DealContact>(builder => builder.HasOne<Customer>().WithMany().HasForeignKey(contact => contact.CustomerId));
        modelBuilder.Entity<DealFollower>(builder =>
        {
            builder.HasKey(follower => new { follower.DealId, follower.CustomerId });
            builder.HasOne<Customer>().WithMany().HasForeignKey(follower => follower.CustomerId);
        });
        modelBuilder.Entity<DealSecret>(builder =>
        {
            builder.HasKey(secret => new { secret.DealId, secret.Slot });
            builder.Property<List<string>>("_seen").HasColumnName("seen");
        });
        modelBuilder.Entity<DealDocument>();
        modelBuilder.Entity<Comment>();
        modelBuilder.Entity<DocumentPage>();
        modelBuilder.Entity<User>().Ignore(user => user.ExternalIdentities);
        modelBuilder.Entity<Customer>(builder => builder.OwnsOne(customer => customer.Address));
        modelBuilder.Entity<QueueItem>();
        modelBuilder.Entity<Projection>();
        modelBuilder.AddFoundationAudit();
        // Um app pode dar outro nome à tabela (a Central dá): nada na plataforma pode contar com o nome padrão.
        modelBuilder.Entity<AuditEntry>().ToTable("audit_trail");
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>Um segredo com nome na chave, e uma lista privada que só a máquina preenche.</summary>
public sealed class DealSecret
{
    private List<string> _seen = [];

    public Guid DealId { get; init; }

    public required string Slot { get; init; }

    public int Turn { get; set; }

    public void See(string what) => _seen = [.. _seen, what];
}

/// <summary>Os nomes que o app saberia dizer, contando quantas vezes foi perguntado.</summary>
public sealed class TestNames(Dictionary<Guid, string> known) : IAuditPersonNames
{
    public int Asked { get; private set; }

    public string? NameOf(Guid personId)
    {
        Asked++;
        return known.GetValueOrDefault(personId);
    }
}

public sealed class TestActor : ICurrentActor
{
    public Guid? UserId { get; set; }
}

/// <summary>
/// Um banco próprio por classe de prova, num Postgres de verdade: em Docker (Testcontainers) ou o
/// apontado por <c>FOUNDATION_TEST_DATABASE</c> (<c>scripts/test-services.sh</c>). Sem nenhum dos dois, as
/// provas são puladas com o motivo.
/// </summary>
public sealed class AuditDatabase : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _connectionString;
    private string? _unavailable;

    /// <summary>A conexão do banco da classe; nula sem Postgres disponível.</summary>
    public string? ConnectionStringOrNull => _connectionString;

    /// <summary>As opções de um app: nomes estáveis, raiz e o que fica de fora.</summary>
    public static AuditOptions AppOptions()
    {
        var options = new AuditOptions();
        options.Entity<DealDocument>().Name("document").PartOf<Deal>(document => document.DealId);
        options.Entity<Deal>().ListedIn<Customer>(deal => deal.CustomerId).Unfold(deal => deal.Terms).Unfold(deal => deal.Route, nameof(RouteStage.Name));
        options.Entity<DocumentPage>().PartOf<DealDocument>(page => page.DocumentId);
        options.Entity<DealContact>().Name("deal-contact").PartOf<Deal>(contact => contact.DealId).LabelFrom(contact => contact.CustomerId).RefersTo<Customer>(contact => contact.ReferredBy);
        options.Entity<Customer>().Facts(customer => customer.Name, customer => customer.DeletedAt);
        options.Entity<DealFollower>().Name("deal-follower").PartOf<Deal>(follower => follower.DealId);
        options.Entity<DealSecret>().Name("deal-secret").PartOf<Deal>(secret => secret.DealId).Label(secret => secret.Slot).Ignore("_seen");
        options.Entity<Comment>().Label(comment => comment.Body).PartOf(comment => comment.Target, target => target.Split('/') switch
        {
            ["deal", var id] => AuditRoot.Of<Deal>(Guid.Parse(id)),
            ["customer", var id] => AuditRoot.Of<Customer>(Guid.Parse(id)),
            _ => null,
        });
        options.Ignore<Projection>();
        return options;
    }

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

        var name = $"audit_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {name}");
        _connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = name }.ConnectionString;

        await using var db = CreateContext(new TenantContext());
        await db.Database.EnsureCreatedAsync();
    }

    public TestDbContext CreateContext(
        ITenantContext tenant,
        TestActor? actor = null,
        AuditScope? scope = null,
        AuditOptions? options = null,
        TimeProvider? clock = null,
        IAuditPersonNames? names = null,
        ActorScope? actors = null,
        SoftDeleteScope? deletions = null)
    {
        clock ??= TimeProvider.System;
        actor ??= new TestActor();
        var settings = Options.Create(options ?? AppOptions());
        var builder = new DbContextOptionsBuilder<TestDbContext>()
            .UseFoundationNpgsql(Ready())
            .AddInterceptors(
                new EntityStampingInterceptor(tenant, actor, clock),
                new SoftDeleteInterceptor(deletions ?? new SoftDeleteScope(), actor, clock),
                new AuditInterceptor(settings, new AuditModel(settings), scope ?? new AuditScope(), new CurrentActorAuditProvider(actor, () => names, actors), tenant, clock));
        return new TestDbContext(builder.Options, tenant);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connectionString is not null)
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {new NpgsqlConnectionStringBuilder(_connectionString).Database} WITH (FORCE)");
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_server);
        await connection.OpenAsync();
#pragma warning disable CA2100 // Nome de banco gerado aqui (prefixo + Guid), nunca entrada externa.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }

    private string Ready()
    {
        if (_unavailable is not null)
        {
            Assert.Skip($"Sem Docker para o Postgres: {_unavailable}");
        }

        return _connectionString!;
    }
}
