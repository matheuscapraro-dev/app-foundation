using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Foundation.Persistence.Diagnostics;

/// <summary>
/// Conta os comandos que uma unidade de trabalho (uma requisição HTTP, um job) manda ao banco, e o
/// tempo somado deles. Muitas consultas numa unidade só é o sinal do N+1 (uma consulta por item de uma
/// lista): a requisição que passa do limite vira aviso no log, e as provas do app podem conferir o
/// número exato.
/// </summary>
/// <remarks>
/// O contador vale para o fluxo assíncrono em que <see cref="Begin"/> foi chamado (e os que nascem
/// dele). Todo contexto que herda de <see cref="PlatformDbContext"/> já conta; fora de uma unidade,
/// nada é contado.
/// </remarks>
public sealed class DatabaseQueries
{
    private static readonly AsyncLocal<DatabaseQueries?> CurrentUnit = new();

    private int _count;
    private long _elapsedTicks;

    private DatabaseQueries()
    {
    }

    /// <summary>A unidade em andamento neste fluxo, ou nulo.</summary>
    public static DatabaseQueries? Current => CurrentUnit.Value;

    /// <summary>Comandos enviados até agora.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>Tempo somado dos comandos enviados até agora.</summary>
    public TimeSpan Elapsed => TimeSpan.FromTicks(Interlocked.Read(ref _elapsedTicks));

    /// <summary>
    /// Começa uma unidade neste fluxo; o <see cref="Unit.Dispose"/> devolve a anterior. Unidade dentro de
    /// unidade conta só na de dentro.
    /// </summary>
    public static Unit Begin()
    {
        var previous = CurrentUnit.Value;
        var queries = new DatabaseQueries();
        CurrentUnit.Value = queries;
        return new Unit(queries, previous);
    }

    internal void Record(TimeSpan duration)
    {
        Interlocked.Increment(ref _count);
        Interlocked.Add(ref _elapsedTicks, duration.Ticks);
    }

    /// <summary>Uma unidade aberta por <see cref="Begin"/>.</summary>
    public sealed class Unit : IDisposable
    {
        private readonly DatabaseQueries? _previous;

        internal Unit(DatabaseQueries queries, DatabaseQueries? previous)
        {
            Queries = queries;
            _previous = previous;
        }

        public DatabaseQueries Queries { get; }

        public void Dispose() => CurrentUnit.Value = _previous;
    }
}

/// <summary>Soma cada comando executado na unidade de <see cref="DatabaseQueries"/> em andamento.</summary>
internal sealed class DatabaseQueriesInterceptor : DbCommandInterceptor
{
    public static readonly DatabaseQueriesInterceptor Instance = new();

    private DatabaseQueriesInterceptor()
    {
    }

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Record(eventData);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        Record(eventData);
        return ValueTask.FromResult(result);
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Record(eventData);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Record(eventData);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        Record(eventData);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        Record(eventData);
        return ValueTask.FromResult(result);
    }

    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData) =>
        DatabaseQueries.Current?.Record(eventData.Duration);

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        DatabaseQueries.Current?.Record(eventData.Duration);
        return Task.CompletedTask;
    }

    private static void Record(CommandExecutedEventData eventData) => DatabaseQueries.Current?.Record(eventData.Duration);
}
