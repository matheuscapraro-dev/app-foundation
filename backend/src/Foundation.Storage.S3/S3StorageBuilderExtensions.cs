using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Storage.Hosting;

namespace Foundation.Storage.S3;

public static class S3StorageBuilderExtensions
{
    /// <summary>
    /// O provedor <c>S3</c>: <c>Storage:Containers:{container}:S3:{Endpoint,Region,Bucket,AccessKey,SecretKey,Prefix}</c>.
    /// A configuração de quem escolheu S3 é conferida na partida.
    /// </summary>
    public static StorageBuilder AddS3(this StorageBuilder builder)
    {
        builder.Services.AddSingleton<IValidateOptions<S3BlobOptions>, S3BlobOptionsValidator>();
        return builder.AddProvider<S3BlobStorageProvider>(S3BlobStorageProvider.ProviderName, (container, section) =>
            builder.Services.AddOptions<S3BlobOptions>(container).Bind(section.GetSection(S3BlobStorageProvider.ProviderName)).ValidateOnStart());
    }
}

internal sealed class S3BlobStorageProvider(IOptionsMonitor<S3BlobOptions> options, TimeProvider timeProvider) : IBlobStorageProvider
{
    public const string ProviderName = "S3";

    public string Name => ProviderName;

    public (IBlobStore Store, IBlobUrlSigner Signer) Create(string container)
    {
        var settings = options.Get(container);
        var store = new S3BlobStore(CreateClient(settings), settings, timeProvider);
        return (store, store);
    }

    internal static AmazonS3Client CreateClient(S3BlobOptions settings)
    {
        var config = new AmazonS3Config
        {
            ServiceURL = settings.Endpoint,
            AuthenticationRegion = settings.Region,
            ForcePathStyle = settings.ForcePathStyle,
            // Os checksums que o SDK 4 manda por padrão (CRC32 em trailer) o R2 não aceita.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            RetryMode = RequestRetryMode.Standard,
            MaxErrorRetry = settings.MaxRetries,
            Timeout = settings.Timeout,
        };

        return new AmazonS3Client(new BasicAWSCredentials(settings.AccessKey, settings.SecretKey), config);
    }
}

/// <summary>Só confere quem escolheu S3: os outros containers podem deixar a seção vazia.</summary>
internal sealed class S3BlobOptionsValidator(IOptionsMonitor<BlobContainerOptions> containers) : IValidateOptions<S3BlobOptions>
{
    public ValidateOptionsResult Validate(string? name, S3BlobOptions options)
    {
        if (name is null || !string.Equals(containers.Get(name).Provider, S3BlobStorageProvider.ProviderName, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOptionsResult.Skip;
        }

        var missing = new List<string>();
        foreach (var (field, value) in new[]
        {
            (nameof(options.Endpoint), options.Endpoint),
            (nameof(options.Bucket), options.Bucket),
            (nameof(options.AccessKey), options.AccessKey),
            (nameof(options.SecretKey), options.SecretKey),
        })
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                missing.Add($"Storage:Containers:{name}:S3:{field} é obrigatório (variável de ambiente ou user-secrets).");
            }
        }

        if (!string.IsNullOrWhiteSpace(options.Endpoint) && !Uri.TryCreate(options.Endpoint, UriKind.Absolute, out _))
        {
            missing.Add($"Storage:Containers:{name}:S3:Endpoint precisa ser um endereço completo (https://...).");
        }

        if (Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint) && endpoint.AbsolutePath.Trim('/').Length > 0)
        {
            missing.Add($"Storage:Containers:{name}:S3:Endpoint vai sem o bucket no caminho (o bucket fica em Bucket).");
        }

        return missing.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(missing);
    }
}
