using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Persistence.Tests;

/// <summary>As peças sem banco: registro de eventos, gatilhos de NOTIFY e a validação das opções.</summary>
public sealed class BuildingBlocksTests
{
    [Fact]
    public void The_registry_maps_names_and_types_both_ways()
    {
        var registry = PostgresDatabase.Events;

        Assert.Equal("order.placed", registry.NameOf(typeof(OrderPlaced)));
        Assert.Equal(typeof(OrderRenamed), registry.TypeOf("order.renamed"));
        Assert.Null(registry.TypeOf("order.unknown"));
        Assert.Throws<InvalidOperationException>(() => registry.NameOf(typeof(Unnamed)));
    }

    [Fact]
    public void An_event_without_a_name_or_with_a_repeated_one_fails_at_startup()
    {
        var unnamed = Assert.Throws<InvalidOperationException>(() => DomainEventRegistry.FromTypes(typeof(Unnamed)));
        Assert.Contains("[DomainEvent", unnamed.Message, StringComparison.Ordinal);

        var repeated = Assert.Throws<InvalidOperationException>(() => DomainEventRegistry.FromTypes(typeof(OrderPlaced), typeof(Impostor)));
        Assert.Contains("order.placed", repeated.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_notify_trigger_is_one_notice_per_statement_and_comes_with_its_undo()
    {
        var migration = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        migration.CreateInsertNotifyTrigger("outgoing_messages", "app_outgoing", "notify_outgoing_message");
        migration.DropInsertNotifyTrigger("outgoing_messages", "notify_outgoing_message");

        var (create, drop) = (((SqlOperation)migration.Operations[0]).Sql, ((SqlOperation)migration.Operations[1]).Sql);
        Assert.Contains("pg_notify('app_outgoing', '')", create, StringComparison.Ordinal);
        Assert.Contains("CREATE TRIGGER outgoing_messages_notify", create, StringComparison.Ordinal);
        Assert.Contains("FOR EACH STATEMENT", create, StringComparison.Ordinal);
        Assert.Contains("DROP FUNCTION IF EXISTS notify_outgoing_message()", drop, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("app'; DROP TABLE x; --")]
    [InlineData("Maiuscula")]
    [InlineData("")]
    [InlineData("nome-com-hifen")]
    public void Names_that_could_inject_sql_are_refused(string channel)
    {
        var migration = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");

        Assert.Throws<ArgumentException>(() => migration.CreateInsertNotifyTrigger("outbox_messages", channel, "notify_outbox"));
        Assert.Throws<ArgumentException>(() => PostgresNotify.EnsureValidChannel(channel));
    }

    [Fact]
    public void An_invalid_outbox_channel_stops_the_startup()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new HostEnvironmentStub());
        services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        services.AddDomainEventProcessing<TestDbContext>(outbox => outbox.NotificationChannel = "canal inválido");
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<DomainEventOutboxOptions>>().Value);
    }

    public sealed record Unnamed : IDomainEvent;

    [DomainEvent("order.placed")]
    public sealed record Impostor : IDomainEvent;

    private sealed class HostEnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "testes";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
