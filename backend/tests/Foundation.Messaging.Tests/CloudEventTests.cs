using System.Diagnostics;
using System.Text.Json;
using Foundation.Contracts;
using Foundation.Contracts.Sample;

namespace Foundation.Messaging.Tests;

public sealed class CloudEventTests
{
    [Fact]
    public void Envelope_survives_the_wire_and_follows_the_contract()
    {
        var message = Samples.Contact();

        var parsed = CloudEvent.Parse(message.ToJsonBytes());

        Assert.Equal(message.Id, parsed.Id);
        Assert.Equal(message.Type, parsed.Type);
        Assert.Equal(message.Time, parsed.Time);
        Assert.Equal(message.Subject, parsed.Subject);
        Assert.Equal(message.DataAs<ContactCreatedV1>(), parsed.DataAs<ContactCreatedV1>());
        Assert.Empty(ContractSchemas.Validate(parsed.ToJsonElement()));
    }

    [Fact]
    public void Envelope_uses_the_cloudevents_names_and_keeps_empty_data_fields_explicit()
    {
        var json = JsonDocument.Parse(Samples.Contact(phone: null).ToJsonBytes()).RootElement;

        Assert.Equal("1.0", json.GetProperty("specversion").GetString());
        Assert.Equal(MessageTypes.SampleContactCreatedV1, json.GetProperty("type").GetString());
        Assert.False(json.TryGetProperty("expiresat", out _));
        Assert.Equal(JsonValueKind.Null, json.GetProperty("data").GetProperty("phone").ValueKind);
    }

    [Fact]
    public void Id_is_a_time_ordered_uuid()
    {
        var message = Samples.Contact();

        // Os 48 primeiros bits de um UUID v7 são o instante em milissegundos: o id ordena como o tempo.
        Assert.Equal(7, message.Id.Version);
        var milliseconds = Convert.ToInt64(message.Id.ToString("N")[..12], 16);
        Assert.Equal(message.Time.ToUnixTimeMilliseconds(), milliseconds);
    }

    [Fact]
    public void Message_carries_the_producer_trace_so_the_consumer_can_link_to_it()
    {
        using var activity = new Activity("publisher").SetIdFormat(ActivityIdFormat.W3C).Start();

        var message = Samples.Contact();

        var context = Assert.NotNull(message.ProducerContext());
        Assert.Equal(activity.TraceId, context.TraceId);
        Assert.Equal(activity.SpanId, context.SpanId);
    }

    [Fact]
    public void Message_without_trace_has_no_producer_context()
    {
        Assert.Null(Activity.Current);

        Assert.Null(Samples.Contact().ProducerContext());
    }

    [Fact]
    public void Unreadable_envelope_is_a_json_error()
    {
        Assert.ThrowsAny<JsonException>(() => CloudEvent.Parse("não é json"u8));
        Assert.ThrowsAny<JsonException>(() => CloudEvent.Parse("null"u8));
    }

    [Fact]
    public void Dead_letter_subject_names_the_app_and_the_type()
    {
        var options = new MessagingOptions { App = "worker" };

        Assert.Equal($"foundation.dlq.worker.{MessageTypes.SampleContactCreatedV1}", options.DeadLetterSubject(MessageTypes.SampleContactCreatedV1));
        Assert.Equal("foundation://worker", options.Source);
    }
}
