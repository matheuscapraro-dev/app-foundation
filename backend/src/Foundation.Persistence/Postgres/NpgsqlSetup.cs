using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Foundation.Persistence;

public static class NpgsqlSetup
{
    /// <summary>A tabela de histórico das migrations, no padrão de nomes dos apps.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    /// <summary>
    /// Postgres no padrão dos apps da Foundation: nomes em snake_case (tabelas, colunas, índices) e o
    /// histórico de migrations em <see cref="MigrationsHistoryTable"/>.
    /// </summary>
    public static DbContextOptionsBuilder UseFoundationNpgsql(
        this DbContextOptionsBuilder builder,
        string connectionString,
        Action<NpgsqlDbContextOptionsBuilder>? configure = null) =>
        builder
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable(MigrationsHistoryTable);
                configure?.Invoke(npgsql);
            })
            .UseSnakeCaseNamingConvention();

    /// <inheritdoc cref="UseFoundationNpgsql(DbContextOptionsBuilder, string, Action{NpgsqlDbContextOptionsBuilder})"/>
    public static DbContextOptionsBuilder<TContext> UseFoundationNpgsql<TContext>(
        this DbContextOptionsBuilder<TContext> builder,
        string connectionString,
        Action<NpgsqlDbContextOptionsBuilder>? configure = null)
        where TContext : DbContext =>
        (DbContextOptionsBuilder<TContext>)UseFoundationNpgsql((DbContextOptionsBuilder)builder, connectionString, configure);
}
