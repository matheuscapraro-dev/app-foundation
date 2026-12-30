using System.Net;
using System.Net.ServerSentEvents;
using System.Text.Json;

namespace Foundation.Realtime.Tests;

public sealed record StreamHello(long Seq, bool Reset);

/// <summary>Lê o stream de eventos como um navegador faria: conexão aberta, um evento por vez.</summary>
internal sealed class StreamClient : IAsyncDisposable
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpResponseMessage _response;
    private readonly CancellationTokenSource _lifetime;
    private readonly IAsyncEnumerator<SseItem<string>> _events;

    private StreamClient(HttpResponseMessage response, Stream body, CancellationTokenSource lifetime)
    {
        _response = response;
        _lifetime = lifetime;
        _events = SseParser.Create(body).EnumerateAsync(lifetime.Token).GetAsyncEnumerator(lifetime.Token);
    }

    public static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpRequestMessage request, string? lastEventId = null)
    {
        if (lastEventId is not null)
        {
            request.Headers.TryAddWithoutValidation("Last-Event-ID", lastEventId);
        }

        using (request)
        {
            return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);
        }
    }

    public static async Task<StreamClient> OpenAsync(HttpClient client, HttpRequestMessage request, string? lastEventId = null)
    {
        var response = await SendAsync(client, request, lastEventId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        var lifetime = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStreamAsync(lifetime.Token);
        return new StreamClient(response, body, lifetime);
    }

    /// <summary>O próximo evento. Por padrão pula os sinais de vida, que chegam a qualquer momento.</summary>
    public async Task<SseItem<string>> NextAsync(bool includePings = false, TimeSpan? timeout = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        deadline.CancelAfter(timeout ?? DefaultTimeout);

        while (true)
        {
            var moved = await _events.MoveNextAsync().AsTask().WaitAsync(deadline.Token);
            Assert.True(moved, "O servidor encerrou o stream antes do evento esperado.");

            if (includePings || _events.Current.EventType != "ping")
            {
                return _events.Current;
            }
        }
    }

    public async Task<StreamHello> HelloAsync()
    {
        var hello = await NextAsync();
        Assert.Equal("hello", hello.EventType);
        return JsonSerializer.Deserialize<StreamHello>(hello.Data, Json)!;
    }

    /// <summary>O próximo evento deste tipo, pulando os outros (que chegam na ordem em que aconteceram).</summary>
    public async Task<SseItem<string>> NextOfTypeAsync(string eventType)
    {
        while (true)
        {
            var next = await NextAsync();
            if (next.EventType == eventType)
            {
                return next;
            }
        }
    }

    /// <summary>Verdadeiro se o servidor encerrou a conexão (fim do stream) dentro do prazo.</summary>
    public async Task<bool> EndsWithinAsync(TimeSpan timeout)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        deadline.CancelAfter(timeout);

        try
        {
            while (await _events.MoveNextAsync().AsTask().WaitAsync(deadline.Token))
            {
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifetime.CancelAsync();

        try
        {
            await _events.DisposeAsync();
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException)
        {
            // A conexão foi cortada de propósito.
        }

        _response.Dispose();
        _lifetime.Dispose();
    }
}
