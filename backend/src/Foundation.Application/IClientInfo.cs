namespace Foundation.Application;

/// <summary>Dados do cliente HTTP usados em auditoria de sessão.</summary>
public interface IClientInfo
{
    string? IpAddress { get; }

    string? UserAgent { get; }
}
