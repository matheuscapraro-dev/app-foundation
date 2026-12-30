using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Foundation.Persistence;

/// <summary>
/// Os gatilhos que acordam quem processa uma fila guardada no banco (<see cref="NotifiedBatchProcessor"/>).
/// Usados nas migrations do app: a tabela é dele, o padrão é este.
/// </summary>
public static partial class PostgresNotify
{
    /// <summary>
    /// Cria a função e o gatilho que avisam no <paramref name="channel"/> a cada INSERT confirmado em
    /// <paramref name="table"/>, sem conteúdo. Um aviso por comando, e avisos iguais na mesma transação
    /// viram um só: lote grande não vira tempestade de avisos.
    /// </summary>
    public static void CreateInsertNotifyTrigger(this MigrationBuilder migrationBuilder, string table, string channel, string function)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        EnsureValidIdentifier(table, nameof(table));
        EnsureValidChannel(channel);
        EnsureValidIdentifier(function, nameof(function));

        migrationBuilder.Sql(
            $"""
            CREATE FUNCTION {function}() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                PERFORM pg_notify('{channel}', '');
                RETURN NULL;
            END;
            $$;

            CREATE TRIGGER {table}_notify
            AFTER INSERT ON {table}
            FOR EACH STATEMENT EXECUTE FUNCTION {function}();
            """);
    }

    /// <summary>Desfaz o <see cref="CreateInsertNotifyTrigger"/> (no <c>Down</c> da migration).</summary>
    public static void DropInsertNotifyTrigger(this MigrationBuilder migrationBuilder, string table, string function)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        EnsureValidIdentifier(table, nameof(table));
        EnsureValidIdentifier(function, nameof(function));

        migrationBuilder.Sql(
            $"""
            DROP TRIGGER IF EXISTS {table}_notify ON {table};
            DROP FUNCTION IF EXISTS {function}();
            """);
    }

    /// <summary>Canal válido: minúsculas, dígitos e sublinhado, até 63 caracteres (nunca entrada externa).</summary>
    public static void EnsureValidChannel(string channel) => EnsureValidIdentifier(channel, nameof(channel));

    /// <summary>Se o nome serve de canal, tabela ou função nos comandos gerados aqui.</summary>
    public static bool IsValidIdentifier(string? value) => !string.IsNullOrEmpty(value) && Identifier().IsMatch(value);

    private static void EnsureValidIdentifier(string value, string parameter)
    {
        if (!IsValidIdentifier(value))
        {
            throw new ArgumentException($"'{value}' não é um identificador válido: use [a-z_][a-z0-9_]*, até 63 caracteres.", parameter);
        }
    }

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
