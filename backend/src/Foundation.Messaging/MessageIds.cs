using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Foundation.Messaging;

/// <summary>Ids de mensagem.</summary>
public static class MessageIds
{
    /// <summary>
    /// Um UUID v7 que é sempre o mesmo para a mesma chave: os 48 bits de tempo vêm de
    /// <paramref name="time"/> (em milissegundos) e o resto, do SHA-256 da chave. Serve para o fato que só
    /// acontece uma vez por entidade ("contato criado"): gravado de novo (republicação, reprocessamento),
    /// sai com o mesmo id, e o barramento e a inbox de cada consumidor descartam a cópia.
    /// </summary>
    /// <param name="time">Quando o fato aconteceu (a criação da entidade), não quando foi gravado.</param>
    /// <param name="key">O que identifica o fato: o tipo e a entidade (<c>foundation.crm.contact.created.v1/0192…</c>).</param>
    public static Guid Stable(DateTimeOffset time, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(key), hash);

        // RFC 9562: 48 bits de tempo (big-endian), versão 7 no nibble alto do byte 6, variante 10 no byte 8.
        Span<byte> bytes = stackalloc byte[16];
        var milliseconds = (ulong)Math.Max(0, time.ToUnixTimeMilliseconds());
        Span<byte> timestamp = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(timestamp, milliseconds);
        timestamp[2..].CopyTo(bytes);
        hash[..10].CopyTo(bytes[6..]);
        bytes[6] = (byte)(0x70 | (bytes[6] & 0x0F));
        bytes[8] = (byte)(0x80 | (bytes[8] & 0x3F));
        return new Guid(bytes, bigEndian: true);
    }
}
