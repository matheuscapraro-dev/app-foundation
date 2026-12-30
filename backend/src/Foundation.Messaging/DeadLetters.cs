using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;

namespace Foundation.Messaging;

/// <summary>Uma mensagem na fila de falhas do app, com o motivo e o corpo original, inteiro.</summary>
/// <param name="Sequence">A posição no stream da fila de falhas: é o id para ler, reprocessar ou apagar.</param>
/// <param name="Type">O tipo da mensagem (último pedaço do assunto); <c>unreadable</c> quando o envelope nem abria.</param>
/// <param name="Body">O corpo como chegou. Pode ter dado pessoal: quem mostra decide o que mascarar.</param>
public sealed record DeadLetter(
    ulong Sequence,
    string Subject,
    string Type,
    DateTimeOffset StoredAt,
    string? Reason,
    string? Consumer,
    string? OriginalSubject,
    int? Deliveries,
    ReadOnlyMemory<byte> Body);

/// <summary>Uma página da fila de falhas, mais recentes primeiro.</summary>
/// <param name="Total">Quantas mensagens do app a fila guarda ao todo (não só as da janela).</param>
/// <param name="Truncated">Havia mais na janela do que o limite pedido; as mais antigas ficaram de fora.</param>
public sealed record DeadLetterPage(IReadOnlyList<DeadLetter> Items, long Total, bool Truncated);

/// <summary>
/// Lê e limpa a fila de falhas <b>deste app</b> (<c>&lt;prefixo&gt;.&lt;app&gt;.&gt;</c>): nunca enxerga nem
/// mexe na de outro app. Ler não consome: a mensagem fica lá até alguém apagar ou a retenção vencer.
/// </summary>
public sealed class DeadLetterStore(INatsConnection connection, IOptions<MessagingOptions> options)
{
    /// <summary>Teto de mensagens lidas numa listagem, para a tela nunca varrer a fila inteira.</summary>
    public const int MaxScan = 5_000;

    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

    private readonly NatsJSContext _jetStream = new(connection);

    private string Prefix => $"{options.Value.DeadLetterPrefix}.{options.Value.App}.";

    private string Filter => $"{Prefix}>";

    private string Stream => options.Value.DeadLetterStream;

    /// <summary>As mensagens que chegaram desde <paramref name="since"/>, mais recentes primeiro, até <paramref name="limit"/>.</summary>
    public async Task<DeadLetterPage> ListAsync(DateTimeOffset since, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var total = await CountAsync(cancellationToken);
        if (total == 0)
        {
            return new DeadLetterPage([], 0, Truncated: false);
        }

        var consumer = await _jetStream.CreateOrderedConsumerAsync(
            Stream,
            new NatsJSOrderedConsumerOpts
            {
                FilterSubjects = [Filter],
                DeliverPolicy = ConsumerConfigDeliverPolicy.ByStartTime,
                OptStartTime = since,
            },
            cancellationToken);

        // Lê para frente (o JetStream não lê de trás para frente) e guarda só as últimas `limit`.
        var window = new Queue<DeadLetter>(limit);
        var truncated = false;
        var scanned = 0;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReadTimeout);
        try
        {
            await foreach (var message in consumer.ConsumeAsync<byte[]>(cancellationToken: timeout.Token))
            {
                if (window.Count == limit)
                {
                    window.Dequeue();
                    truncated = true;
                }

                window.Enqueue(From(message.Subject, message.Metadata?.Sequence.Stream ?? 0, message.Metadata?.Timestamp ?? default, message.Headers, message.Data));
                if (++scanned >= MaxScan || message.Metadata?.NumPending == 0)
                {
                    truncated |= scanned >= MaxScan && message.Metadata?.NumPending > 0;
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Nada novo na janela pedida: o consumidor ordenado espera para sempre por mensagens novas.
        }

        return new DeadLetterPage([.. window.Reverse()], total, truncated);
    }

    /// <summary>Uma mensagem pela posição; nula se não existe ou não é deste app.</summary>
    public async Task<DeadLetter?> GetAsync(ulong sequence, CancellationToken cancellationToken)
    {
        try
        {
            var stream = await _jetStream.GetStreamAsync(Stream, cancellationToken: cancellationToken);
            var stored = (await stream.GetAsync(new StreamMsgGetRequest { Seq = sequence }, cancellationToken)).Message;
            return stored.Subject.StartsWith(Prefix, StringComparison.Ordinal)
                ? From(stored.Subject, stored.Seq, stored.Time, ParseHeaders(stored.Hdrs), stored.Data)
                : null;
        }
        catch (NatsJSApiException exception) when (exception.Error.Code == 404)
        {
            return null;
        }
    }

    /// <summary>Apaga uma mensagem deste app da fila (depois de reprocessada ou descartada por alguém).</summary>
    /// <returns>Falso se ela não existe (já apagada) ou não é deste app.</returns>
    public async Task<bool> DeleteAsync(ulong sequence, CancellationToken cancellationToken)
    {
        if (await GetAsync(sequence, cancellationToken) is null)
        {
            return false;
        }

        var stream = await _jetStream.GetStreamAsync(Stream, cancellationToken: cancellationToken);
        var deleted = await stream.DeleteMessageAsync(new StreamMsgDeleteRequest { Seq = sequence }, cancellationToken);
        return deleted.Success;
    }

    /// <summary>Quantas mensagens do app a fila guarda.</summary>
    public async Task<long> CountAsync(CancellationToken cancellationToken)
    {
        var stream = await _jetStream.GetStreamAsync(Stream, new StreamInfoRequest { SubjectsFilter = Filter }, cancellationToken);
        return stream.Info.State.Subjects?.Values.Sum() ?? 0;
    }

    private DeadLetter From(string subject, ulong sequence, DateTimeOffset storedAt, NatsHeaders? headers, ReadOnlyMemory<byte> body) => new(
        sequence,
        subject,
        subject.StartsWith(Prefix, StringComparison.Ordinal) ? subject[Prefix.Length..] : subject,
        storedAt,
        Header(headers, MessageHeaders.DeadLetterReason) is { } reason ? MessageHeaders.DecodeText(reason) : null,
        Header(headers, MessageHeaders.DeadLetterConsumer),
        Header(headers, MessageHeaders.DeadLetterOriginalSubject),
        int.TryParse(Header(headers, MessageHeaders.DeadLetterDeliveries), NumberStyles.None, CultureInfo.InvariantCulture, out var deliveries) ? deliveries : null,
        body);

    private static string? Header(NatsHeaders? headers, string name) =>
        headers is not null && headers.TryGetValue(name, out var value) ? value.ToString() : null;

    /// <summary>Os cabeçalhos de uma mensagem lida pela API do stream: base64 de <c>NATS/1.0\r\nChave: valor\r\n...</c>.</summary>
    internal static NatsHeaders? ParseHeaders(string? encoded)
    {
        if (string.IsNullOrEmpty(encoded))
        {
            return null;
        }

        var headers = new NatsHeaders();
        var text = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        foreach (var line in text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
        }

        return headers;
    }
}
