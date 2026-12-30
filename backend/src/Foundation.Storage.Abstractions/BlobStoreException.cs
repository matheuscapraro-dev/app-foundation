namespace Foundation.Storage;

/// <summary>O que deu errado no provedor, num vocabulário que não depende de qual ele é.</summary>
public enum BlobErrorKind
{
    /// <summary>Fora do ar, tempo esgotado, rede: tentar de novo mais tarde resolve.</summary>
    Unavailable = 0,

    /// <summary>O provedor pediu calma (429/503): tentar de novo, mais devagar.</summary>
    Throttled = 1,

    /// <summary>Credencial recusada ou sem permissão no bucket: só a configuração resolve.</summary>
    Unauthorized = 2,

    /// <summary>O pedido em si não serve (ex.: arquivo grande demais para o provedor).</summary>
    Rejected = 3,
}

public sealed class BlobStoreException : Exception
{
    public BlobStoreException()
    {
    }

    public BlobStoreException(string message)
        : base(message)
    {
    }

    public BlobStoreException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public BlobStoreException(BlobErrorKind kind, string message, Exception? innerException = null)
        : base(message, innerException) => Kind = kind;

    public BlobErrorKind Kind { get; }

    /// <summary>Vale tentar de novo depois (a falha é passageira).</summary>
    public bool IsTransient => Kind is BlobErrorKind.Unavailable or BlobErrorKind.Throttled;
}
