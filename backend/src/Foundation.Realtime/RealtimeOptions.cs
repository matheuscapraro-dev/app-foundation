using System.ComponentModel.DataAnnotations;

namespace Foundation.Realtime;

public sealed class RealtimeOptions
{
    public const string SectionName = "Realtime";

    /// <summary>
    /// Sem evento novo nesse intervalo, o stream manda um sinal de vida. Precisa ser menor que o
    /// tempo ocioso que o proxy na frente da API tolera (a Cloudflare corta em 100 s).
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00.050", "00:01:30")]
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Tempo máximo de uma conexão. Ao fim dele o servidor encerra e o navegador reconecta sozinho,
    /// passando de novo pela autenticação: é o que limita por quanto tempo uma sessão revogada
    /// continua recebendo eventos.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "01:00:00")]
    public TimeSpan MaxConnectionLifetime { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Abas simultâneas por pessoa, por instância. Acima disso a conexão nova é recusada com 429.</summary>
    [Range(1, 1000)]
    public int MaxConnectionsPerUser { get; init; } = 10;

    /// <summary>
    /// Por quanto tempo os eventos ficam guardados para retomada. Quem volta depois disso recebe um
    /// aviso para recarregar os dados, em vez de eventos.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "30.00:00:00")]
    public TimeSpan Retention { get; init; } = TimeSpan.FromHours(24);

    /// <summary>De quanto em quanto tempo o worker apaga os eventos que passaram de <see cref="Retention"/>.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan PruneInterval { get; init; } = TimeSpan.FromHours(1);
}
