using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Realtime;

/// <summary>Um registro do app (um pedido, uma cotação), como a auditoria e as notas o chamam: o tipo e o id.</summary>
public sealed partial record PresenceRecord
{
    public const int MaxPartLength = 64;

    private PresenceRecord(string type, string id) => (Type, Id) = (type, id);

    public string Type { get; }

    public string Id { get; }

    /// <summary>Só letras, números, ponto, hífen e sublinhado, até 64 de cada lado: o par viaja no aviso do banco.</summary>
    public static PresenceRecord? TryCreate(string? type, string? id) =>
        type is not null && id is not null && Part().IsMatch(type) && Part().IsMatch(id) ? new PresenceRecord(type, id) : null;

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Part();
}

/// <summary>Uma pessoa que está com o registro aberto, e desde quando.</summary>
public sealed record PersonPresence(Guid UserId, DateTimeOffset Since);

/// <summary>
/// Quem está com cada registro aberto agora. É passageiro de propósito: vive na memória de cada
/// instância da API, que se avisam pelo canal do stream, e quem para de dar sinal some sozinho. Nada vai
/// para o banco, então não há histórico de quem olhou o quê.
/// </summary>
public interface IRecordPresence
{
    /// <summary>A pessoa está com o registro aberto (repita enquanto estiver). Devolve quem mais está, do mais antigo ao mais novo.</summary>
    Task<IReadOnlyList<PersonPresence>> StayAsync(Guid tenantId, Guid userId, PresenceRecord record, CancellationToken cancellationToken);

    /// <summary>A pessoa fechou o registro.</summary>
    Task LeaveAsync(Guid tenantId, Guid userId, PresenceRecord record, CancellationToken cancellationToken);
}

/// <summary>O que esta instância sabe de quem está onde. Junta o que chega das telas dela e das outras instâncias.</summary>
internal sealed class PresenceBoard(TimeProvider timeProvider)
{
    /// <summary>Sem sinal por esse tempo, a pessoa não está mais lá: três sinais perdidos (<see cref="PresenceOptions.Interval"/>).</summary>
    public static readonly TimeSpan Expiry = PresenceOptions.Interval * 3;

    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid TenantId, PresenceRecord Record), Dictionary<Guid, Stay>> _records = [];
    private DateTimeOffset _nextSweep = timeProvider.GetUtcNow() + Expiry;

    public int RecordCount
    {
        get
        {
            lock (_gate)
            {
                return _records.Count;
            }
        }
    }

    public void Apply(PresenceSignal signal)
    {
        var now = timeProvider.GetUtcNow();
        var key = (signal.TenantId, signal.Record);
        lock (_gate)
        {
            Sweep(now);
            if (!_records.TryGetValue(key, out var people))
            {
                if (!signal.Present)
                {
                    return;
                }

                _records[key] = people = [];
            }

            if (signal.Present)
            {
                var since = people.TryGetValue(signal.UserId, out var stay) && now - stay.LastSeen < Expiry ? stay.Since : now;
                people[signal.UserId] = new Stay(since, now);
            }
            else if (people.Remove(signal.UserId) && people.Count == 0)
            {
                _records.Remove(key);
            }
        }
    }

    public IReadOnlyList<PersonPresence> Others(Guid tenantId, Guid userId, PresenceRecord record)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            return _records.TryGetValue((tenantId, record), out var people)
                ? [.. people
                    .Where(person => person.Key != userId && now - person.Value.LastSeen < Expiry)
                    .OrderBy(person => person.Value.Since)
                    .Select(person => new PersonPresence(person.Key, person.Value.Since))]
                : [];
        }
    }

    // De tempos em tempos, tira quem parou de dar sinal: sem isso, cada aba fechada de repente ficaria na memória.
    private void Sweep(DateTimeOffset now)
    {
        if (now < _nextSweep)
        {
            return;
        }

        _nextSweep = now + Expiry;
        foreach (var (key, people) in _records.ToList())
        {
            foreach (var (person, stay) in people.ToList())
            {
                if (now - stay.LastSeen >= Expiry)
                {
                    people.Remove(person);
                }
            }

            if (people.Count == 0)
            {
                _records.Remove(key);
            }
        }
    }

    private readonly record struct Stay(DateTimeOffset Since, DateTimeOffset LastSeen);
}

public static class PresenceOptions
{
    /// <summary>De quanto em quanto tempo a tela aberta dá sinal (vai na resposta, para a tela não ter o número dela).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);
}

/// <summary>
/// Um "estou aqui" (ou "saí") no canal do stream. Vai no mesmo canal para não abrir outra conexão de escuta por
/// app; a instância que ainda não conhece este aviso o ignora, porque ele não é o id de uma empresa.
/// </summary>
internal sealed record PresenceSignal(Guid TenantId, Guid UserId, PresenceRecord Record, bool Present)
{
    private const string Prefix = "presence";

    public string Format() =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}|{TenantId:N}|{UserId:N}|{(Present ? '1' : '0')}|{Record.Type}|{Record.Id}");

    public static PresenceSignal? TryParse(string payload)
    {
        var parts = payload.Split('|');
        return parts is [Prefix, var tenant, var user, "0" or "1", var type, var id]
            && Guid.TryParseExact(tenant, "N", out var tenantId)
            && Guid.TryParseExact(user, "N", out var userId)
            && PresenceRecord.TryCreate(type, id) is { } record
                ? new PresenceSignal(tenantId, userId, record, parts[3] == "1")
                : null;
    }
}

internal sealed class RecordPresence<TContext>(TContext db, PresenceBoard board) : IRecordPresence
    where TContext : DbContext
{
    public async Task<IReadOnlyList<PersonPresence>> StayAsync(
        Guid tenantId,
        Guid userId,
        PresenceRecord record,
        CancellationToken cancellationToken)
    {
        await SignalAsync(new PresenceSignal(tenantId, userId, record, Present: true), cancellationToken);
        return board.Others(tenantId, userId, record);
    }

    public Task LeaveAsync(Guid tenantId, Guid userId, PresenceRecord record, CancellationToken cancellationToken) =>
        SignalAsync(new PresenceSignal(tenantId, userId, record, Present: false), cancellationToken);

    // Aqui na hora, para a resposta já valer; as outras instâncias (e esta, de novo, sem efeito) pelo aviso do banco.
    private async Task SignalAsync(PresenceSignal signal, CancellationToken cancellationToken)
    {
        board.Apply(signal);
        await db.Database.ExecuteSqlAsync($"SELECT pg_notify({RealtimeChannel.Name}, {signal.Format()})", cancellationToken);
    }
}
