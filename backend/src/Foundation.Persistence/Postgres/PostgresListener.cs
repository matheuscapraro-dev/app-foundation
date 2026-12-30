using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Foundation.Persistence;

public sealed class PostgresListenerOptions
{
    /// <summary>Nome da connection string (<c>ConnectionStrings:{nome}</c>) do banco escutado.</summary>
    [Required]
    public string ConnectionStringName { get; set; } = "Database";

    /// <summary>Prefixo do <c>application_name</c> das conexões de escuta (aparece em <c>pg_stat_activity</c>).</summary>
    [Required]
    public string ApplicationName { get; set; } = "foundation";

    /// <summary>Espera antes de reconectar depois de uma queda.</summary>
    [Range(typeof(TimeSpan), "00:00:00.050", "00:05:00")]
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(3);
}

/// <summary>
/// Mantém uma conexão com o Postgres em LISTEN e repassa cada aviso. Aviso é só um "acorda": quem
/// usa precisa continuar funcionando sem ele (lendo o banco de tempos em tempos), porque o NOTIFY
/// não é entregue a quem estava desconectado.
/// </summary>
public sealed partial class PostgresListener(
    IConfiguration configuration,
    IOptions<PostgresListenerOptions> options,
    ILogger<PostgresListener> logger)
{
    private readonly PostgresListenerOptions _options = options.Value;

    /// <summary>
    /// Escuta até o cancelamento, reconectando sozinho. <paramref name="onConnected"/> roda a cada
    /// (re)conexão: é a hora de reler o que pode ter passado enquanto não havia escuta.
    /// </summary>
    public async Task RunAsync(
        string channel,
        Action<string> onNotification,
        Action onConnected,
        CancellationToken stoppingToken)
    {
        PostgresNotify.EnsureValidChannel(channel);
        ArgumentNullException.ThrowIfNull(onNotification);
        ArgumentNullException.ThrowIfNull(onConnected);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ListenAsync(channel, onNotification, onConnected, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Qualquer falha da conexão vira nova tentativa; a escuta não pode morrer.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogListenerFailed(exception, channel, _options.RetryDelay.TotalSeconds);
            }

            try
            {
                await Task.Delay(_options.RetryDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ListenAsync(
        string channel,
        Action<string> onNotification,
        Action onConnected,
        CancellationToken stoppingToken)
    {
        var connectionString = configuration.GetConnectionString(_options.ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Connection string '{_options.ConnectionStringName}' não configurada.");
        }

        // Conexão dedicada e de vida longa: fora do pool, com keepalive para notar queda de rede.
        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Pooling = false,
            KeepAlive = 30,
            ApplicationName = $"{_options.ApplicationName}-listen-{channel}",
        };

        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        connection.Notification += (_, notification) => onNotification(notification.Payload);

        await connection.OpenAsync(stoppingToken);

#pragma warning disable CA2100 // O canal passou por PostgresNotify.EnsureValidChannel (só [a-z0-9_]).
        await using (var listen = new NpgsqlCommand($"LISTEN {channel}", connection))
#pragma warning restore CA2100
        {
            await listen.ExecuteNonQueryAsync(stoppingToken);
        }

        LogListening(channel);
        onConnected();

        while (!stoppingToken.IsCancellationRequested)
        {
            await connection.WaitAsync(stoppingToken);
        }
    }

    [LoggerMessage(EventId = 2100, Level = LogLevel.Information, Message = "Escutando avisos do banco no canal {Channel}")]
    private partial void LogListening(string channel);

    [LoggerMessage(
        EventId = 2101,
        Level = LogLevel.Error,
        Message = "A escuta do canal {Channel} caiu; nova tentativa em {RetrySeconds}s")]
    private partial void LogListenerFailed(Exception exception, string channel, double retrySeconds);
}
