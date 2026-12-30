using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;
using Foundation.Application;

namespace Foundation.Persistence;

/// <summary>
/// <see cref="TextSearch.Contains"/> na consulta: <c>strpos(lower(translate(coluna, …)), lower(translate(busca, …))) &gt; 0</c>.
/// Só funções que vêm no Postgres; a função não vai para o banco, então não há migration.
/// </summary>
internal static class TextSearchTranslation
{
    // A tradução entra depois de o EF escolher os tipos: cada pedaço já diz o seu.
    private static readonly StringTypeMapping TextType = new("text", System.Data.DbType.String);

    public static void AddTextSearch(this ModelBuilder modelBuilder) =>
        modelBuilder
            .HasDbFunction(typeof(TextSearch).GetMethod(nameof(TextSearch.Contains))!)
            .HasTranslation(arguments => new SqlBinaryExpression(
                System.Linq.Expressions.ExpressionType.GreaterThan,
                Function("strpos", IntTypeMapping.Default, Fold(arguments[0]), Fold(arguments[1])),
                new SqlConstantExpression(0, IntTypeMapping.Default),
                typeof(bool),
                BoolTypeMapping.Default));

    private static SqlFunctionExpression Fold(SqlExpression text) =>
        Function("lower", TextType, Function("translate", TextType, text, Text(TextSearch.AccentsFrom), Text(TextSearch.AccentsTo)));

    private static SqlConstantExpression Text(string value) => new(value, TextType);

    private static SqlFunctionExpression Function(string name, RelationalTypeMapping type, params SqlExpression[] arguments) =>
        new(name, arguments, nullable: true, argumentsPropagateNullability: arguments.Select(_ => true), type.ClrType, type);
}
