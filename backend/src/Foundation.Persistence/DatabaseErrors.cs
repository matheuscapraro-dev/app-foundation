using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Foundation.Persistence;

/// <summary>Traduz erros do Postgres para quem trata a resposta, sem que precise conhecer o driver.</summary>
public static class DatabaseErrors
{
    public static bool IsUniqueViolation(Exception exception) =>
        exception is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } };

    public static bool IsConcurrencyConflict(Exception exception) => exception is DbUpdateConcurrencyException;
}
