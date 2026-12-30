using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Foundation.Storage.Local;

/// <summary>
/// Os links "assinados" do disco local: o mesmo papel da URL pré-assinada do S3, para que o app use
/// o mesmo fluxo (pedir link, o navegador subir ou baixar, confirmar) em desenvolvimento e nas
/// provas. O token leva o container, a chave, o método, a validade e o tipo, com HMAC-SHA256; quem
/// atende é o endpoint de <c>Foundation.Storage.AspNetCore</c>.
/// </summary>
public sealed class LocalBlobLinks
{
    private readonly byte[] _key;
    private readonly string _basePath;
    private readonly TimeProvider _time;

    public LocalBlobLinks(IOptions<LocalBlobLinkOptions> options, TimeProvider? timeProvider = null)
    {
        var settings = options.Value;
        // Sem chave configurada, uma por processo: basta, porque quem assina e quem atende é a mesma API.
        _key = string.IsNullOrEmpty(settings.SigningKey) ? RandomNumberGenerator.GetBytes(32) : Encoding.UTF8.GetBytes(settings.SigningKey);
        _basePath = settings.BasePath.TrimEnd('/');
        _time = timeProvider ?? TimeProvider.System;
    }

    public SignedRequest Sign(LocalBlobLink link)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            new Payload(link.Container, link.Key.Value, link.Method, link.ExpiresAt.ToUnixTimeSeconds(), link.ContentType, link.ContentDisposition),
            LocalLinkJson.Default.Payload);
        var token = $"{Base64Url.EncodeToString(payload)}.{Base64Url.EncodeToString(HMACSHA256.HashData(_key, payload))}";
        var headers = link.Method == "PUT" && link.ContentType is { } type
            ? new Dictionary<string, string> { ["Content-Type"] = type }
            : new Dictionary<string, string>();
        return new SignedRequest(new Uri($"{_basePath}/{token}", UriKind.RelativeOrAbsolute), link.Method, headers, link.ExpiresAt);
    }

    /// <summary>O link do token, se a assinatura confere e ele não venceu.</summary>
    public bool TryRead(string token, out LocalBlobLink? link)
    {
        link = null;
        var dot = token.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0)
        {
            return false;
        }

        try
        {
            var payload = Base64Url.DecodeFromChars(token.AsSpan(0, dot));
            var signature = Base64Url.DecodeFromChars(token.AsSpan(dot + 1));
            if (!CryptographicOperations.FixedTimeEquals(signature, HMACSHA256.HashData(_key, payload)))
            {
                return false;
            }

            var data = JsonSerializer.Deserialize(payload, LocalLinkJson.Default.Payload);
            if (data is null || !BlobKey.TryParse(data.K, out var key))
            {
                return false;
            }

            var expiresAt = DateTimeOffset.FromUnixTimeSeconds(data.E);
            if (expiresAt <= _time.GetUtcNow())
            {
                return false;
            }

            link = new LocalBlobLink(data.C, key, data.M, expiresAt, data.T, data.D);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal sealed record Payload(string C, string K, string M, long E, string? T, string? D);
}

/// <summary>O que um link local autoriza.</summary>
/// <param name="Method"><c>GET</c> (baixar) ou <c>PUT</c> (subir).</param>
/// <param name="ContentType">No PUT, o tipo exigido; no GET, o tipo a devolver (nulo: o guardado).</param>
public sealed record LocalBlobLink(string Container, BlobKey Key, string Method, DateTimeOffset ExpiresAt, string? ContentType, string? ContentDisposition);

public sealed class LocalBlobLinkOptions
{
    /// <summary>
    /// Onde o endpoint dos links locais atende, como o navegador o vê (relativo à origem do app,
    /// ex.: <c>/api/v1/storage/local</c>).
    /// </summary>
    public string BasePath { get; set; } = "/storage/local";

    /// <summary>Chave do HMAC. Vazia: uma aleatória por processo (o normal em desenvolvimento).</summary>
    public string? SigningKey { get; set; }

    /// <summary>O maior arquivo que o endpoint local aceita num PUT.</summary>
    public long MaxUploadBytes { get; set; } = 1L << 30;
}

[JsonSerializable(typeof(LocalBlobLinks.Payload))]
internal sealed partial class LocalLinkJson : JsonSerializerContext;
