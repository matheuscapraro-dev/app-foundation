using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Persistence;

namespace TemplateApp.Infrastructure.Persistence;

internal static class AppDbContextSetup
{
    public const string ConnectionStringName = "Database";
}

/// <summary>
/// Usado só pelo <c>dotnet ef</c> (criar migrations), para não depender de subir a API inteira.
/// A connection string vem de <c>ConnectionStrings__Database</c> ou cai no padrão de desenvolvimento.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
            ?? "Host=localhost;Port=5439;Database=templateapp;Username=templateapp;Password=templateapp_dev";

        var options = new DbContextOptionsBuilder<AppDbContext>();
        options.UseFoundationNpgsql(connectionString);
        return new AppDbContext(options.Options, new TenantContext());
    }
}

public static class DatabaseMigration
{
    /// <summary>Aplica as migrations pendentes. Cria o banco se ele ainda não existir.</summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}
