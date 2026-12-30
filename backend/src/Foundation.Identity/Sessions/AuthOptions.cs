using System.ComponentModel.DataAnnotations;

namespace Foundation.Identity;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>Chave do provedor de identidade em <c>Auth:Providers</c>. Vem da configuração do ambiente.</summary>
    [Required]
    public string CentralProvider { get; init; } = "foundation";

    /// <summary>Permite que qualquer pessoa crie uma empresa nova. Desligue enquanto houver uma só.</summary>
    public bool AllowSelfSignup { get; init; }

    /// <summary>
    /// E-mails que podem criar uma empresa mesmo com <see cref="AllowSelfSignup"/> desligado. É assim
    /// que nasce a primeira empresa (e o primeiro dono) numa instalação fechada.
    /// </summary>
    public IReadOnlyList<string> BootstrapOwners { get; init; } = [];

    [Required]
    public SessionSettings Session { get; init; } = new();

    /// <summary>
    /// Se esta pessoa pode criar uma empresa: cadastro aberto, ou e-mail comprovado na lista de
    /// <see cref="BootstrapOwners"/>.
    /// </summary>
    public bool MayCreateCompany(ExternalIdentityInfo identity) =>
        AllowSelfSignup
        || (identity is { EmailVerified: true, Email: { Length: > 0 } email }
            && BootstrapOwners.Any(owner => string.Equals(User.NormalizeEmail(owner), User.NormalizeEmail(email), StringComparison.Ordinal)));
}

public sealed class SessionSettings
{
    [Required]
    [MinLength(1)]
    public string CookieName { get; init; } = "session";

    /// <summary>Exige HTTPS para o cookie. Só desligue em desenvolvimento local sem TLS.</summary>
    public bool SecureCookie { get; init; } = true;

    /// <summary>Tempo sem uso até a sessão expirar.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromDays(14);

    /// <summary>Vida máxima da sessão, mesmo com uso contínuo.</summary>
    public TimeSpan AbsoluteLifetime { get; init; } = TimeSpan.FromDays(60);

    /// <summary>Intervalo mínimo entre gravações de "último acesso" (evita um UPDATE por requisição).</summary>
    public TimeSpan TouchInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Tempo em cache da sessão validada. Também é o atraso máximo para uma revogação valer em
    /// outras instâncias da API.
    /// </summary>
    public TimeSpan CacheDuration { get; init; } = TimeSpan.FromSeconds(30);
}
