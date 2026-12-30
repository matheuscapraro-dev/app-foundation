using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Foundation.Identity;

/// <summary>
/// Segredo opaco de 256 bits: o token da sessão (no cookie) e o dos links por e-mail (confirmação,
/// redefinição de senha, convite). O banco só guarda o hash.
/// </summary>
public static class SecretToken
{
    /// <summary>256 bits aleatórios, em Base64Url (cabe numa URL sem escapar).</summary>
    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// SHA-256 sem salt é suficiente aqui: o token tem entropia alta, não é uma senha, então não há
    /// ataque de dicionário a mitigar. Um vazamento do banco não permite reconstruir os tokens.
    /// </summary>
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
