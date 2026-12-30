using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;

namespace Foundation.Messaging;

/// <summary>Um stream agora: quantas mensagens guarda, quanto ocupa e o intervalo de tempo delas.</summary>
public sealed record StreamStatus(string Name, long Messages, long Bytes, DateTimeOffset? FirstAt, DateTimeOffset? LastAt, long Consumers);

/// <summary>
/// Um consumidor durável agora. <see cref="Pending"/> é o atraso: mensagens no stream que ele ainda não
/// recebeu; <see cref="AckPending"/>, as que recebeu e ainda está processando (ou vai receber de novo).
/// </summary>
/// <param name="AckFloor">A posição no stream até onde ele confirmou tudo: toda mensagem até aqui já foi lida.</param>
/// <param name="FilterSubjects">Os assuntos que ele assina (vazio: o stream inteiro).</param>
public sealed record ConsumerStatus(
    string Name,
    string Stream,
    ulong Pending,
    int AckPending,
    int Redelivered,
    ulong Delivered,
    DateTimeOffset? LastDeliveredAt,
    ulong AckFloor = 0,
    IReadOnlyList<string>? FilterSubjects = null)
{
    /// <summary>O app dono do consumidor, pela convenção de nome <c>&lt;app&gt;-&lt;finalidade&gt;</c>.</summary>
    public string App => Name.Split('-', 2)[0];

    /// <summary>Se o consumidor assina este assunto.</summary>
    public bool Wants(string subject) =>
        FilterSubjects is not { Count: > 0 } || FilterSubjects.Any(filter => SubjectFilter.Matches(filter, subject));

    /// <summary>Onde está uma mensagem do stream para este consumidor.</summary>
    public ReadState StateOf(ulong sequence) =>
        sequence <= AckFloor ? ReadState.Read
        : sequence <= Delivered ? ReadState.InProgress
        : ReadState.Waiting;
}

/// <summary>Onde está uma mensagem para um consumidor.</summary>
public enum ReadState
{
    /// <summary>Ainda não foi entregue a ele.</summary>
    Waiting = 0,

    /// <summary>Foi entregue e não confirmada: em processamento, esperando nova tentativa ou (se esgotou) na fila de falhas.</summary>
    InProgress,

    /// <summary>Confirmada: o consumidor terminou (com sucesso ou mandando para a fila de falhas dele).</summary>
    Read,
}

/// <summary>Quantas mensagens de um tipo estão na fila de falhas de um app consumidor.</summary>
public sealed record DeadLetterCount(string ConsumerApp, string Type, long Count);

/// <summary>
/// Leitura do estado do barramento para telas, métricas e diagnóstico. Só lê; nada aqui muda stream nem
/// consumidor. Stream ou consumidor que não existe volta nulo (não é erro: o app pode ainda não ter criado).
/// </summary>
public sealed class BusInspector(INatsConnection connection, IOptions<MessagingOptions> options)
{
    private readonly NatsJSContext _jetStream = new(connection);

    public async Task<StreamStatus?> StreamAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var stream = await _jetStream.GetStreamAsync(name, cancellationToken: cancellationToken);
            var state = stream.Info.State;
            return new StreamStatus(name, state.Messages, state.Bytes, Time(state.FirstTs, state.Messages), Time(state.LastTs, state.Messages), state.ConsumerCount);
        }
        catch (NatsJSApiException exception) when (exception.Error.Code == 404)
        {
            return null;
        }
    }

    public async Task<ConsumerStatus?> ConsumerAsync(string stream, string name, CancellationToken cancellationToken)
    {
        try
        {
            return From((await _jetStream.GetConsumerAsync(stream, name, cancellationToken)).Info);
        }
        catch (NatsJSApiException exception) when (exception.Error.Code == 404)
        {
            return null;
        }
    }

    /// <summary>Todos os consumidores de um stream (quem lê o que o app publica). Vazio se o stream não existe.</summary>
    public async Task<IReadOnlyList<ConsumerStatus>> ConsumersAsync(string stream, CancellationToken cancellationToken)
    {
        var consumers = new List<ConsumerStatus>();
        try
        {
            await foreach (var consumer in _jetStream.ListConsumersAsync(stream, cancellationToken))
            {
                consumers.Add(From(consumer.Info));
            }
        }
        catch (NatsJSApiException exception) when (exception.Error.Code == 404)
        {
            return [];
        }

        return [.. consumers.OrderBy(consumer => consumer.Name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// As mensagens dos assuntos <paramref name="subjects"/> (os do app que publica, como <c>foundation.crm.&gt;</c>)
    /// que estão na fila de falhas de algum consumidor, por app consumidor e tipo. Só conta: não lê corpo.
    /// </summary>
    public async Task<IReadOnlyList<DeadLetterCount>> DeadLettersAsync(IEnumerable<string> subjects, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subjects);
        var settings = options.Value;
        var prefix = settings.DeadLetterPrefix + ".";
        var counts = new Dictionary<(string App, string Type), long>();
        foreach (var subject in subjects)
        {
            // foundation.dlq.<app consumidor>.<tipo>: o tipo começa pelos assuntos do produtor.
            var filter = $"{prefix}*.{subject}";
            IDictionary<string, long>? found;
            try
            {
                var stream = await _jetStream.GetStreamAsync(settings.DeadLetterStream, new StreamInfoRequest { SubjectsFilter = filter }, cancellationToken);
                found = stream.Info.State.Subjects;
            }
            catch (NatsJSApiException exception) when (exception.Error.Code == 404)
            {
                return [];
            }

            foreach (var (dlqSubject, count) in found ?? new Dictionary<string, long>())
            {
                var rest = dlqSubject[prefix.Length..];
                var dot = rest.IndexOf('.', StringComparison.Ordinal);
                if (dot <= 0)
                {
                    continue;
                }

                var key = (rest[..dot], rest[(dot + 1)..]);
                counts[key] = counts.GetValueOrDefault(key) + count;
            }
        }

        return [.. counts.Select(pair => new DeadLetterCount(pair.Key.App, pair.Key.Type, pair.Value))
            .OrderBy(entry => entry.ConsumerApp, StringComparer.Ordinal)
            .ThenBy(entry => entry.Type, StringComparer.Ordinal)];
    }

    private static ConsumerStatus From(ConsumerInfo info) => new(
        info.Name,
        info.StreamName,
        info.NumPending,
        info.NumAckPending,
        info.NumRedelivered,
        info.Delivered.StreamSeq,
        info.Delivered.LastActive,
        info.AckFloor.StreamSeq,
        info.Config.FilterSubjects is { Count: > 0 } filters ? [.. filters]
            : info.Config.FilterSubject is { Length: > 0 } filter ? [filter]
            : []);

    private static DateTimeOffset? Time(string? value, long messages) =>
        messages > 0 && DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;
}

/// <summary>Casamento de assunto com filtro do NATS: <c>*</c> vale um token, <c>&gt;</c> no fim vale um ou mais.</summary>
public static class SubjectFilter
{
    public static bool Matches(string filter, string subject)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(subject);
        var filterTokens = filter.Split('.');
        var subjectTokens = subject.Split('.');
        for (var index = 0; index < filterTokens.Length; index++)
        {
            if (filterTokens[index] == ">")
            {
                return index == filterTokens.Length - 1 && subjectTokens.Length > index;
            }

            if (index >= subjectTokens.Length
                || (filterTokens[index] != "*" && !string.Equals(filterTokens[index], subjectTokens[index], StringComparison.Ordinal)))
            {
                return false;
            }
        }

        return filterTokens.Length == subjectTokens.Length;
    }
}
