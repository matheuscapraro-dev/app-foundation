using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace Foundation.Application.Tests;

public sealed class WorkTelemetryTests : IDisposable
{
    private readonly List<Activity> _activities = [];
    private readonly ActivityListener _listener;
    private readonly MeterListener _meters = new();
    private readonly List<(double Value, Dictionary<string, object?> Tags)> _durations = [];

    public WorkTelemetryTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == WorkTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _activities.Add,
        };
        ActivitySource.AddActivityListener(_listener);
        _meters.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == WorkTelemetry.Name)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _meters.SetMeasurementEventCallback<double>((_, value, tags, _) =>
            _durations.Add((value, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value))));
        _meters.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _meters.Dispose();
    }

    [Fact]
    public void A_unit_of_work_continues_the_trace_of_who_started_it()
    {
        var traceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

        using (var work = WorkTelemetry.Start(new ListLogger(), "app.delivery", traceParent))
        {
            work.Succeeded();
        }

        var activity = Assert.Single(_activities);
        Assert.Equal("0af7651916cd43dd8448eb211c80319c", activity.TraceId.ToString());
        Assert.Equal("app.delivery", activity.OperationName);
    }

    [Fact]
    public void Context_added_midway_reaches_later_logs_and_the_summary()
    {
        var logger = new ListLogger();

        using (var work = WorkTelemetry.Start(logger, "app.delivery"))
        {
            work.With(TelemetryTags.TenantId, "empresa-1");
            logger.Log(LogLevel.Information, new EventId(1), "no meio", null, (state, _) => state);
            work.With("app.delivery.id", "d-9");
            work.Failed("connector.unauthorized");
        }

        var middle = logger.Entries[0];
        Assert.Equal("empresa-1", middle.Scope[TelemetryTags.TenantId]);
        var summary = logger.Entries[^1];
        Assert.Equal(LogLevel.Warning, summary.Level);
        Assert.Contains("app.delivery terminou: failed (connector.unauthorized)", summary.Message, StringComparison.Ordinal);
        Assert.Equal("d-9", summary.Scope["app.delivery.id"]);
        Assert.Equal(WorkOutcomes.Failed, summary.Scope[TelemetryTags.WorkOutcome]);
        Assert.Equal(ActivityStatusCode.Error, Assert.Single(_activities).Status);
        var (_, tags) = Assert.Single(_durations, duration => Equals(duration.Tags[TelemetryTags.WorkOperation], "app.delivery"));
        Assert.Equal("failed", tags[TelemetryTags.WorkOutcome]);
        Assert.Equal("connector.unauthorized", tags[TelemetryTags.ErrorCode]);
    }

    [Fact]
    public async Task RunAsync_marks_success_and_an_exception_as_failure()
    {
        var logger = new ListLogger();

        using (var ok = WorkTelemetry.Start(logger, "app.sync"))
        {
            await ok.RunAsync(_ => Task.CompletedTask);
            Assert.Equal(WorkOutcomes.Succeeded, ok.Outcome);
        }

        using (var broken = WorkTelemetry.Start(logger, "app.sync"))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => broken.RunAsync(_ => throw new InvalidOperationException("quebrou")));
            Assert.Equal(WorkOutcomes.Failed, broken.Outcome);
        }

        Assert.Contains(logger.Entries, entry => entry.Message.Contains("app.sync terminou: failed (exception)", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_an_outcome_the_summary_says_abandoned()
    {
        var logger = new ListLogger();

        WorkTelemetry.Start(logger, "app.sync").Dispose();

        Assert.Contains("abandoned", Assert.Single(logger.Entries).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_summary_state_carries_only_the_fixed_template()
    {
        var logger = new ListLogger();

        using (var work = WorkTelemetry.Start(logger, "app.delivery"))
        {
            work.Retrying("connector.rate_limited");
        }

        var state = Assert.Single(Assert.Single(logger.Entries).State);
        Assert.Equal("{OriginalFormat}", state.Key);
        Assert.Equal(
            "{foundation.work.operation} terminou: {foundation.work.outcome} ({foundation.error.code}) em {foundation.work.duration_ms} ms",
            state.Value);
    }

    private sealed class ListLogger : ILogger
    {
        private readonly Stack<IReadOnlyDictionary<string, object?>> _scopes = new();

        public List<(LogLevel Level, string Message, Dictionary<string, object?> Scope, KeyValuePair<string, object?>[] State)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            if (state is IReadOnlyDictionary<string, object?> dictionary)
            {
                _scopes.Push(dictionary);
                return new Pop(_scopes);
            }

            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((
                logLevel,
                formatter(state, exception),
                _scopes.SelectMany(scope => scope).ToDictionary(pair => pair.Key, pair => pair.Value),
                state is IEnumerable<KeyValuePair<string, object?>> pairs ? [.. pairs] : []));

        private sealed class Pop(Stack<IReadOnlyDictionary<string, object?>> scopes) : IDisposable
        {
            public void Dispose() => scopes.Pop();
        }
    }
}
