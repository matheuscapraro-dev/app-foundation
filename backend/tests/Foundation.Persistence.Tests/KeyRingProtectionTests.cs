using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Foundation.Persistence.Tests;

/// <summary>
/// As chaves do Data Protection no banco: em claro sem certificado; com ele, cifradas (inclusive as
/// antigas, na partida), e quem tem só o banco não abre mais o que o app protegeu.
/// </summary>
public sealed class KeyRingProtectionTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Keys_written_in_clear_are_encrypted_at_startup_and_only_open_with_the_certificate()
    {
        await CreateTableAsync();
        var certificate = NewCertificate();

        string protectedSecret;
        using (var before = await StartAsync(certificate: null))
        {
            protectedSecret = Protector(before).Protect("refresh-token");
            await before.StopAsync(Ct);
        }

        Assert.All(await KeyXmlAsync(), xml => Assert.Contains("requiresEncryption", xml, StringComparison.Ordinal));

        using (var with = await StartAsync(certificate))
        {
            Assert.All(await KeyXmlAsync(), xml =>
            {
                Assert.DoesNotContain("requiresEncryption", xml, StringComparison.Ordinal);
                Assert.Contains("encryptedSecret", xml, StringComparison.Ordinal);
            });
            Assert.Equal("refresh-token", Protector(with).Unprotect(protectedSecret));

            // Chave nova já nasce cifrada.
            with.Services.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
            Assert.All(await KeyXmlAsync(), xml => Assert.DoesNotContain("requiresEncryption", xml, StringComparison.Ordinal));
            await with.StopAsync(Ct);
        }

        using var withoutCertificate = await StartAsync(certificate: null);
        Assert.ThrowsAny<CryptographicException>(() => Protector(withoutCertificate).Unprotect(protectedSecret));
    }

    [Fact]
    public void A_certificate_without_the_private_key_is_refused_at_startup()
    {
        using var rsa = RSA.Create(2048);
        using var full = new CertificateRequest("CN=prova", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddYears(1));
        using var stripped = X509CertificateLoader.LoadCertificate(full.Export(X509ContentType.Cert));
        var publicOnly = Convert.ToBase64String(stripped.Export(X509ContentType.Pkcs12));

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:Certificate"] = publicOnly })
            .Build();

        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddFoundationDataProtection<KeyRingDbContext>(configuration, "Provas"));
        Assert.Contains("chave privada", error.Message, StringComparison.Ordinal);
    }

    private static IDataProtector Protector(IHost host) =>
        host.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("provas");

    private async Task<IHost> StartAsync(string? certificate)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:Certificate"] = certificate });
        builder.Services.AddDbContext<KeyRingDbContext>(options => options.UseNpgsql(database.ConnectionString));
        builder.Services.AddFoundationDataProtection<KeyRingDbContext>(builder.Configuration, "Provas");
        var host = builder.Build();
        await host.StartAsync(Ct);
        return host;
    }

    private async Task CreateTableAsync()
    {
        await using var db = NewContext();
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(Ct);
    }

    private async Task<List<string>> KeyXmlAsync()
    {
        await using var db = NewContext();
        var all = await db.DataProtectionKeys.Select(key => key.Xml!).ToListAsync(Ct);
        Assert.NotEmpty(all);
        return all;
    }

    private KeyRingDbContext NewContext() =>
        new(new DbContextOptionsBuilder<KeyRingDbContext>().UseNpgsql(database.ConnectionString).Options);

    private static string NewCertificate()
    {
        using var rsa = RSA.Create(2048);
        using var certificate = new CertificateRequest("CN=prova", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddYears(1));
        return Convert.ToBase64String(certificate.Export(X509ContentType.Pkcs12));
    }
}

public sealed class KeyRingDbContext(DbContextOptions<KeyRingDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
}
