using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Persistence;

/// <summary>
/// Certificado que cifra as chaves do Data Protection (seção <c>DataProtection</c>). As chaves ficam no
/// banco do app; o certificado, fora dele (na configuração do servidor). Sem ele, quem lê o banco (um
/// dump, um backup, uma consulta vazada) decifra tudo o que o app protege: tokens OAuth, senhas de
/// caixas de e-mail, cookies.
/// </summary>
public sealed class KeyRingProtectionOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>PKCS#12 (.pfx sem senha) em base64, com a chave privada. Vazio: chaves sem cifra.</summary>
    public string? Certificate { get; init; }

    /// <summary>Certificados anteriores, só para abrir chaves antigas depois de uma troca.</summary>
    public IReadOnlyList<string> PreviousCertificates { get; init; } = [];
}

public static class KeyRingProtection
{
    /// <summary>
    /// Data Protection com as chaves em <typeparamref name="TContext"/>, compartilhadas pelas instâncias
    /// do app, e cifradas pelo certificado de <see cref="KeyRingProtectionOptions"/> quando ele vem. Na
    /// partida, as chaves gravadas antes do certificado (em claro) são cifradas no lugar. Fora de
    /// desenvolvimento, sem certificado, a partida avisa no log.
    /// </summary>
    public static IDataProtectionBuilder AddFoundationDataProtection<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string applicationName)
        where TContext : DbContext, IDataProtectionKeyContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);
        var settings = configuration.GetSection(KeyRingProtectionOptions.SectionName).Get<KeyRingProtectionOptions>()
            ?? new KeyRingProtectionOptions();

        var builder = services.AddDataProtection()
            .SetApplicationName(applicationName)
            .PersistKeysToDbContext<TContext>();

        var current = string.IsNullOrWhiteSpace(settings.Certificate) ? null : Load(settings.Certificate, "Certificate");
        if (current is not null)
        {
            var all = settings.PreviousCertificates
                .Select((encoded, index) => Load(encoded, $"PreviousCertificates:{index}"))
                .Prepend(current)
                .ToArray();
            builder.ProtectKeysWithCertificate(current).UnprotectKeysWithAnyCertificate(all);
        }

        services.AddHostedService<KeyRingEncryptionService<TContext>>();
        return builder;
    }

    private static X509Certificate2 Load(string encoded, string name)
    {
        byte[] raw;
        try
        {
            raw = Convert.FromBase64String(encoded.Trim());
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException($"DataProtection:{name} não é base64.", exception);
        }

        var certificate = X509CertificateLoader.LoadPkcs12(raw, password: null);
        if (!certificate.HasPrivateKey)
        {
            throw new InvalidOperationException($"DataProtection:{name} sem a chave privada: as chaves não abririam.");
        }

        return certificate;
    }

    /// <summary>
    /// Cifra, no lugar, as partes de uma chave marcadas como segredo (<c>requiresEncryption</c>), no
    /// mesmo formato que o Data Protection grava quando já nasce com o certificado. Devolve se mudou.
    /// </summary>
    internal static bool EncryptSecrets(XElement key, IXmlEncryptor encryptor)
    {
        var secrets = key.Descendants()
            .Where(element => (bool?)element.Attribute(RequiresEncryption) == true)
            .ToList();
        foreach (var secret in secrets)
        {
            var encrypted = encryptor.Encrypt(new XElement(secret));
            secret.ReplaceWith(new XElement(
                "encryptedSecret",
                new XAttribute("decryptorType", encrypted.DecryptorType.AssemblyQualifiedName!),
                encrypted.EncryptedElement));
        }

        return secrets.Count > 0;
    }

    private static readonly XName RequiresEncryption = XNamespace.Get("http://schemas.asp.net/2015/03/dataProtection") + "requiresEncryption";
}

/// <summary>
/// Na partida: com certificado, cifra as chaves que ainda estão em claro no banco; sem ele, fora de
/// desenvolvimento, avisa. Duas instâncias ao mesmo tempo não atrapalham: as duas cifras abrem.
/// </summary>
internal sealed partial class KeyRingEncryptionService<TContext>(
    IServiceScopeFactory scopes,
    IOptions<KeyManagementOptions> keyManagement,
    IHostEnvironment environment,
    ILogger<KeyRingEncryptionService<TContext>> logger) : IHostedService
    where TContext : DbContext, IDataProtectionKeyContext
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var encryptor = keyManagement.Value.XmlEncryptor;
        if (encryptor is null)
        {
            if (!environment.IsDevelopment())
            {
                LogUnprotected();
            }

            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var keys = await db.DataProtectionKeys.Where(key => key.Xml != null).ToListAsync(cancellationToken);
        var encrypted = 0;
        foreach (var key in keys)
        {
            var element = XElement.Parse(key.Xml!);
            if (KeyRingProtection.EncryptSecrets(element, encryptor))
            {
                key.Xml = element.ToString(SaveOptions.DisableFormatting);
                encrypted++;
            }
        }

        if (encrypted > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            LogEncrypted(encrypted);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(EventId = 2200, Level = LogLevel.Information, Message = "Chaves do Data Protection cifradas com o certificado: {Count}")]
    private partial void LogEncrypted(int count);

    [LoggerMessage(EventId = 2201, Level = LogLevel.Warning, Message = "Chaves do Data Protection sem cifra no banco: defina DataProtection:Certificate")]
    private partial void LogUnprotected();
}
