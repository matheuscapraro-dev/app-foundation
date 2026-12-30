using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Foundation.Identity.AspNetCore;

/// <summary>
/// Aviso do provedor de identidade (Zitadel Actions v2) de que uma conta foi desativada, bloqueada ou removida:
/// as sessões daquela pessoa aqui terminam na hora, sem esperar vencerem. O aviso vem assinado
/// (cabeçalho <c>ZITADEL-Signature</c>: HMAC-SHA256 de <c>{t}.{corpo}</c> com a chave do destino do
/// app); sem a chave configurada, o endpoint não existe.
/// </summary>
internal sealed partial class AccountEvents(
    ExternalProviderRegistry registry,
    ISender sender,
    TimeProvider timeProvider,
    ILogger<AccountEvents> logger)
{
    public const string SignatureHeader = "ZITADEL-Signature";
    public const int MaxBodyLength = 64 * 1024;

    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    private static readonly HashSet<string> AccountEnded = new(StringComparer.Ordinal)
    {
        "user.deactivated",
        "user.locked",
        "user.removed",
    };

    public async Task<IResult> ReceiveAsync(string provider, HttpContext http)
    {
        if (registry.Find(provider)?.EventSigningKey is not { Length: > 0 } signingKey)
        {
            return TypedResults.NotFound();
        }

        if (http.Request.ContentLength is > MaxBodyLength)
        {
            return TypedResults.BadRequest();
        }

        using var reader = new StreamReader(http.Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(http.RequestAborted);
        var now = timeProvider.GetUtcNow();
        if (body.Length > MaxBodyLength || !IsSigned(http.Request.Headers[SignatureHeader].ToString(), body, signingKey, now))
        {
            LogRejected(provider);
            return TypedResults.Unauthorized();
        }

        var (subject, eventType) = Read(body);
        if (subject is null || eventType is null || !AccountEnded.Contains(eventType))
        {
            return TypedResults.Ok();
        }

        var ended = await sender.Send(new EndExternalSession.Command(provider, ExternalSessionId: null, subject, now), http.RequestAborted);
        LogAccepted(eventType, ended.IsSuccess ? ended.Value : 0);
        return TypedResults.Ok();
    }

    /// <summary><c>t=&lt;unix&gt;,v1=&lt;hex&gt;[,v1=...]</c>, dentro da tolerância e com uma assinatura que confere.</summary>
    internal static bool IsSigned(string header, string body, string signingKey, DateTimeOffset now)
    {
        long? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            var (key, value) = (part[..separator], part[(separator + 1)..]);
            if (key == "t" && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                timestamp = parsed;
            }
            else if (key == "v1")
            {
                signatures.Add(value);
            }
        }

        if (timestamp is not { } t || (now - DateTimeOffset.FromUnixTimeSeconds(t)).Duration() > Tolerance)
        {
            return false;
        }

        var expected = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(signingKey),
            Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{t}.{body}")));
        return signatures.Any(signature => Matches(signature, expected));
    }

    private static bool Matches(string hex, byte[] expected)
    {
        if (hex.Length != expected.Length * 2 || !hex.All(char.IsAsciiHexDigit))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hex), expected);
    }

    /// <summary>A pessoa (<c>aggregateID</c> = <c>sub</c>) e o tipo do evento; nulos se o corpo não é o esperado.</summary>
    private static (string? Subject, string? EventType) Read(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            return (
                root.TryGetProperty("aggregateID", out var subject) ? subject.GetString() : null,
                root.TryGetProperty("event_type", out var type) ? type.GetString() : null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    [LoggerMessage(EventId = 1120, Level = LogLevel.Warning, Message = "Aviso de conta de {Provider} recusado: assinatura inválida")]
    private partial void LogRejected(string provider);

    [LoggerMessage(EventId = 1121, Level = LogLevel.Information, Message = "Aviso de conta ({EventType}): {Ended} sessões encerradas")]
    private partial void LogAccepted(string eventType, int ended);
}
