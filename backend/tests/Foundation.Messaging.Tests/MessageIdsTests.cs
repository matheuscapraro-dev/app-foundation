namespace Foundation.Messaging.Tests;

public sealed class MessageIdsTests
{
    private static readonly DateTimeOffset Created = new(2026, 10, 12, 14, 3, 22, 123, TimeSpan.Zero);

    [Fact]
    public void The_same_fact_always_gets_the_same_id()
    {
        const string key = "foundation.sample.contact.created.v1/0192f3a4-6b0d-7e11-8a2c-1b2c3d4e5f60";

        Assert.Equal(MessageIds.Stable(Created, key), MessageIds.Stable(Created, key));
        Assert.NotEqual(MessageIds.Stable(Created, key), MessageIds.Stable(Created, key + "x"));
    }

    [Fact]
    public void A_stable_id_is_a_uuid_v7_carrying_the_time_of_the_fact()
    {
        var id = MessageIds.Stable(Created, "k");
        var bytes = id.ToByteArray(bigEndian: true);
        var milliseconds = 0L;
        for (var index = 0; index < 6; index++)
        {
            milliseconds = (milliseconds << 8) | bytes[index];
        }

        Assert.Equal(7, id.Version);
        Assert.Equal(0b10, bytes[8] >> 6);
        Assert.Equal(Created.ToUnixTimeMilliseconds(), milliseconds);
    }
}
