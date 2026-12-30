using System.Diagnostics;
using Mediator;
using Microsoft.Extensions.Logging;
using Foundation.Application.Behaviors;
using Foundation.Domain;

namespace Foundation.Application.Tests;

public sealed class InstrumentationBehaviorTests : IDisposable
{
    public static class CreateThing
    {
        public sealed record Command : IRequest<Result>;
    }

    private readonly List<Activity> _activities = [];
    private readonly ActivityListener _listener;

    public InstrumentationBehaviorTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == UseCaseTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _activities.Add,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose() => _listener.Dispose();

    [Fact]
    public async Task A_refused_use_case_has_its_span_tagged_and_logged_by_name()
    {
        var logger = new ListLogger<InstrumentationBehavior<CreateThing.Command, Result>>();
        var behavior = new InstrumentationBehavior<CreateThing.Command, Result>(logger);

        await behavior.Handle(
            new CreateThing.Command(),
            (_, _) => ValueTask.FromResult<Result>(Error.Conflict("thing.duplicated", "Já existe.")),
            TestContext.Current.CancellationToken);

        var activity = Assert.Single(_activities, activity => activity.OperationName == "CreateThing.Command");
        Assert.Equal("thing.duplicated", activity.GetTagItem(UseCaseTelemetry.ErrorCodeTag));
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("CreateThing.Command recusado: thing.duplicated", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_exception_marks_the_span_and_goes_up()
    {
        var behavior = new InstrumentationBehavior<CreateThing.Command, Result>(
            new ListLogger<InstrumentationBehavior<CreateThing.Command, Result>>());

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await behavior.Handle(
            new CreateThing.Command(),
            (_, _) => throw new InvalidOperationException("quebrou"),
            TestContext.Current.CancellationToken));

        var activity = Assert.Single(_activities, activity => activity.OperationName == "CreateThing.Command");
        Assert.Equal(ActivityStatusCode.Error, activity.Status);
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
