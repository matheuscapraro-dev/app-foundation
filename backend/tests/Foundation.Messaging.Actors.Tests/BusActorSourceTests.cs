using Microsoft.Extensions.DependencyInjection;
using Foundation.Application;
using Foundation.Messaging.Actors;

namespace Foundation.Messaging.Actors.Tests;

public class BusActorSourceTests
{
    [Theory]
    [InlineData("foundation://finance", "finance")]
    [InlineData("foundation://purchasing/worker", "purchasing")]
    [InlineData("outro", "outro")]
    public void The_app_that_published_the_message_is_who_acts(string source, string app) =>
        Assert.Equal(app, BusActorSource.AppOf(source));

    [Fact]
    public void Outside_a_consumer_nobody_is_assumed_and_registering_twice_does_not_duplicate()
    {
        using var provider = new ServiceCollection().AddFoundationBusActors().AddFoundationBusActors().AddScoped<ActorScope>().BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.Single(scope.ServiceProvider.GetServices<IActorSource>());
        Assert.Null(scope.ServiceProvider.GetRequiredService<ActorScope>().Current);
    }
}
