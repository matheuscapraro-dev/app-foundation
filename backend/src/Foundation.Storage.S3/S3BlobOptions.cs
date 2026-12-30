namespace Foundation.Storage.S3;

/// <summary>Um bucket S3 (<c>Storage:Containers:{container}:S3</c>).</summary>
public sealed class S3BlobOptions
{
    /// <summary>O endereço da API S3, sem o bucket. No R2: <c>https://&lt;conta&gt;.r2.cloudflarestorage.com</c>.</summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>O R2 aceita <c>auto</c>; a Magalu, a AWS e o MinIO, a região deles.</summary>
    public string Region { get; set; } = "auto";

    public string Bucket { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// Parte do bucket reservada a este container (ex.: <c>sample/</c>), para dividir um bucket
    /// entre apps ou ambientes. Vazio: o bucket inteiro.
    /// </summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>O bucket no caminho, não no host. O R2 e a maioria dos compatíveis exigem.</summary>
    public bool ForcePathStyle { get; set; } = true;

    /// <summary>Tempo máximo de cada pedido ao provedor.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(100);

    /// <summary>Novas tentativas do SDK em falha passageira (rede, 5xx, 429), com espera crescente.</summary>
    public int MaxRetries { get; set; } = 3;
}
