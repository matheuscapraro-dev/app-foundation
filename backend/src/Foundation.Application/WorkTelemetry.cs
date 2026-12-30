using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace Foundation.Application;

/// <summary>
/// Telemetria do trabalho de fundo: o que o worker faz fora de uma requisição (um item de fila, uma
/// entrega a um sistema externo, a leitura de uma caixa de e-mail, uma checagem periódica). Cada
/// unidade de trabalho abre um <see cref="WorkScope"/>, que dá a ela o mesmo que uma requisição já tem:
/// um rastro (continuando o de quem originou o trabalho, se veio o traceparent), o contexto em todo log
/// escrito no meio, uma linha de resumo no fim e a métrica <c>foundation.work.duration</c>, por operação e
/// desfecho. O app registra a fonte no OpenTelemetry pelo prefixo <c>Foundation.*</c>
/// (<c>AddFoundationTelemetry</c> já faz) ou por <see cref="Name"/>.
/// </summary>
public static class WorkTelemetry
{
    public const string Name = "Foundation.Work";

    internal static readonly ActivitySource ActivitySource = new(Name);
    internal static readonly Meter Meter = new(Name);

    internal static readonly Histogram<double> Duration = Meter.CreateHistogram(
        "foundation.work.duration",
        unit: "s",
        description: "Duração de cada unidade de trabalho de fundo, por operação e desfecho.",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60, 300] });

    /// <summary>
    /// Começa uma unidade de trabalho. <paramref name="operation"/> é um nome estável e curto, com o app
    /// na frente ("worker.delivery", "sample.mailbox.sync"): é por ele que painel e alerta agrupam.
    /// </summary>
    /// <param name="logger">O logger de quem trabalha; a linha de resumo sai nele.</param>
    /// <param name="traceParent">O traceparent (W3C) de quem originou o trabalho, quando guardado junto
    /// do item (outbox, mensagem do NATS, webhook): o rastro continua o dele.</param>
    public static WorkScope Start(ILogger logger, string operation, string? traceParent = null, ActivityKind kind = ActivityKind.Internal)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        return new WorkScope(logger, operation, traceParent, kind);
    }
}

/// <summary>
/// Uma unidade de trabalho de fundo em andamento (<see cref="WorkTelemetry.Start"/>). Marque o
/// desfecho (<see cref="Succeeded"/>, <see cref="Failed(string, Exception?)"/>, <see cref="Skipped"/>) e
/// descarte: o descarte fecha o rastro e escreve a linha de resumo. Sem desfecho marcado, o resumo sai
/// como "abandoned" (uma exceção passou por cima): prefira <see cref="RunAsync"/>, que marca sozinho.
/// Nunca ponha conteúdo (texto de mensagem, e-mail, documento) no contexto: só ids e códigos.
/// </summary>
public sealed class WorkScope : IDisposable
{
    private readonly ILogger _logger;
    private readonly Activity? _activity;
    private readonly IDisposable? _logScope;
    private readonly long _startedAt = Stopwatch.GetTimestamp();

    // O escopo de log lê este dicionário a cada log: o que entra depois de Start também aparece.
    private readonly Dictionary<string, object?> _context;
    private bool _disposed;

    internal WorkScope(ILogger logger, string operation, string? traceParent, ActivityKind kind)
    {
        _logger = logger;
        Operation = operation;
        var parent = ActivityContext.TryParse(traceParent, null, out var context) ? context : default;
        _activity = WorkTelemetry.ActivitySource.StartActivity(operation, kind, parent);
        _activity?.SetTag(TelemetryTags.WorkOperation, operation);
        _context = new Dictionary<string, object?>(StringComparer.Ordinal) { [TelemetryTags.WorkOperation] = operation };
        _logScope = logger.BeginScope(_context);
    }

    public string Operation { get; }

    /// <summary>O desfecho marcado até agora (<c>null</c> enquanto não marcado).</summary>
    public string? Outcome { get; private set; }

    /// <summary>
    /// Acrescenta contexto ao rastro, aos logs daqui em diante e ao resumo. Use os nomes de
    /// <see cref="TelemetryTags"/> e, para o que é do app, "&lt;app&gt;.&lt;coisa&gt;.id" (worker.delivery.id).
    /// </summary>
    public WorkScope With(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        _context[key] = value;
        _activity?.SetTag(key, value);
        return this;
    }

    public void Succeeded() => Outcome = WorkOutcomes.Succeeded;

    /// <summary>Não havia o que fazer (item já tratado, conexão pausada): não é erro nem sucesso.</summary>
    public void Skipped(string reason)
    {
        Outcome = WorkOutcomes.Skipped;
        With(TelemetryTags.WorkReason, reason);
    }

    /// <summary>Vai ser tentado de novo mais tarde (o terceiro pediu para esperar, limite de requisições).</summary>
    public void Retrying(string errorCode, Exception? exception = null) => Fail(WorkOutcomes.Retrying, errorCode, exception);

    /// <summary>Falhou. <paramref name="errorCode"/> é estável e curto ("connector.unauthorized"), bom para agrupar.</summary>
    public void Failed(string errorCode, Exception? exception = null) => Fail(WorkOutcomes.Failed, errorCode, exception);

    /// <summary>
    /// Roda o trabalho marcando o desfecho: sucesso se terminar, falha ("exception") se lançar, e a
    /// exceção segue para quem chamou. Cancelamento não conta como falha.
    /// </summary>
    public async Task RunAsync(Func<WorkScope, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        try
        {
            await work(this);
            Outcome ??= WorkOutcomes.Succeeded;
        }
        catch (OperationCanceledException)
        {
            Outcome ??= WorkOutcomes.Cancelled;
            throw;
        }
        catch (Exception exception)
        {
            if (Outcome is null or WorkOutcomes.Succeeded)
            {
                Failed("exception", exception);
            }

            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var outcome = Outcome ?? WorkOutcomes.Abandoned;
        var elapsed = Stopwatch.GetElapsedTime(_startedAt);
        _context[TelemetryTags.WorkOutcome] = outcome;
        _context[TelemetryTags.WorkDurationMs] = Math.Round(elapsed.TotalMilliseconds, 1);
        _activity?.SetTag(TelemetryTags.WorkOutcome, outcome);

        var errorCode = _context.GetValueOrDefault(TelemetryTags.ErrorCode) as string;
        var ok = outcome is WorkOutcomes.Succeeded or WorkOutcomes.Skipped or WorkOutcomes.Cancelled;
        var level = ok ? LogLevel.Information : LogLevel.Warning;
        if (_logger.IsEnabled(level))
        {
            var message = ok
                ? string.Create(CultureInfo.InvariantCulture, $"{Operation} terminou: {outcome} em {elapsed.TotalMilliseconds:0} ms")
                : string.Create(CultureInfo.InvariantCulture, $"{Operation} terminou: {outcome} ({errorCode ?? "-"}) em {elapsed.TotalMilliseconds:0} ms");
            _logger.Log(level, ok ? FinishedEvent : FinishedWithErrorEvent, new SummaryState(message, ok), null, static (state, _) => state.ToString());
        }

        WorkTelemetry.Duration.Record(
            elapsed.TotalSeconds,
            new KeyValuePair<string, object?>(TelemetryTags.WorkOperation, Operation),
            new KeyValuePair<string, object?>(TelemetryTags.WorkOutcome, outcome),
            new KeyValuePair<string, object?>(TelemetryTags.ErrorCode, errorCode));

        _logScope?.Dispose();
        _activity?.Dispose();
    }

    private void Fail(string outcome, string errorCode, Exception? exception)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        Outcome = outcome;
        With(TelemetryTags.ErrorCode, errorCode);
        if (exception is not null)
        {
            _activity?.AddException(exception);
            With(TelemetryTags.ErrorType, exception.GetType().FullName);
        }

        if (outcome == WorkOutcomes.Failed)
        {
            _activity?.SetStatus(ActivityStatusCode.Error, errorCode);
        }
    }

    // A linha de resumo: uma por unidade de trabalho, com todo o contexto (pelo escopo). É ela que se
    // filtra no Loki ({...} | foundation_work_outcome="failed").
    private static readonly EventId FinishedEvent = new(7000, "WorkFinished");
    private static readonly EventId FinishedWithErrorEvent = new(7001, "WorkFinishedWithError");

    // O estado da linha de resumo leva só o modelo fixo (agrupa as linhas iguais): operação, desfecho,
    // duração e código já vão pelo escopo com os nomes padrão, e como parâmetros sairiam de novo, com
    // outros nomes, em cada log.
    private sealed class SummaryState(string message, bool ok) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        private const string Format = "{foundation.work.operation} terminou: {foundation.work.outcome} em {foundation.work.duration_ms} ms";
        private const string FormatWithError = "{foundation.work.operation} terminou: {foundation.work.outcome} ({foundation.error.code}) em {foundation.work.duration_ms} ms";

        public int Count => 1;

        public KeyValuePair<string, object?> this[int index] => index == 0
            ? new("{OriginalFormat}", ok ? Format : FormatWithError)
            : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return this[0];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string ToString() => message;
    }
}

/// <summary>Os desfechos de <see cref="WorkScope"/>, os valores de <c>foundation.work.outcome</c>.</summary>
public static class WorkOutcomes
{
    public const string Succeeded = "succeeded";
    public const string Skipped = "skipped";
    public const string Retrying = "retrying";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
    public const string Abandoned = "abandoned";
}
