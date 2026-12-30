using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using Foundation.Application;
using Testcontainers.PostgreSql;

namespace Foundation.Persistence.Tests;

/// <summary>
/// Um banco próprio por classe de prova, num Postgres de verdade: em Docker (Testcontainers) ou o
/// apontado por <c>FOUNDATION_TEST_DATABASE</c> (<c>scripts/test-services.sh</c>). Sem nenhum dos dois, as
/// provas são puladas com o motivo. O esquema é o do <see cref="TestDbContext"/>, mais o gatilho que
/// acorda a outbox, gerado por <see cref="PostgresNotify"/> como numa migration.
/// </summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _server;
    private string? _connectionString;
    private string? _unavailable;

    public string ConnectionString => Ready();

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

        var name = $"persistence_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {name}");
        _connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = name }.ConnectionString;

        await using var db = CreateContext(new TenantContext());
        await db.Database.EnsureCreatedAsync();

        var migration = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        migration.CreateInsertNotifyTrigger(OutboxMessage.TableName, TestDbContext.OutboxChannel, "notify_outbox_message");
        await db.Database.ExecuteSqlRawAsync(((SqlOperation)migration.Operations.Single()).Sql);
    }

    public TestDbContext CreateContext(
        ITenantContext tenant,
        TestActor? actor = null,
        TimeProvider? clock = null,
        DomainEventRegistry? registry = null,
        ActorScope? actors = null)
    {
        clock ??= TimeProvider.System;
        actor ??= new TestActor();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseFoundationNpgsql(Ready())
            .AddInterceptors(
                new EntityStampingInterceptor(tenant, actor, clock),
                new DomainEventOutboxInterceptor(tenant, registry ?? Events, clock, actors ?? new ActorScope([]), actor))
            .Options;
        return new TestDbContext(options, tenant);
    }

    public static DomainEventRegistry Events { get; } = DomainEventRegistry.FromTypes(typeof(OrderPlaced), typeof(OrderRenamed));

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
