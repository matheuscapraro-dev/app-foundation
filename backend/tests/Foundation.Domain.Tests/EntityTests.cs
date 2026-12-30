using Foundation.Domain;

namespace Foundation.Domain.Tests;

public class EntityTests
{
    [DomainEvent("sample.happened")]
    private sealed record SampleHappened : IDomainEvent;

    private sealed class Sample : AggregateRoot
    {
        public void Happen() => Raise(new SampleHappened());
    }

    [Fact]
    public void Ids_are_uuid_v7()
    {
        Assert.Equal(7, new Sample().Id.Version);
    }

    [Fact]
    public void Raised_events_wait_until_cleared()
    {
        var sample = new Sample();

        sample.Happen();
        sample.Happen();

        Assert.Equal(2, sample.DomainEvents.Count);
        sample.ClearDomainEvents();
        Assert.Empty(sample.DomainEvents);
    }
}
