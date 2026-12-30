using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace Foundation.Identity.AspNetCore;

/// <summary>Onde o front e a API do app moram, para os redirecionamentos do login e as rotas.</summary>
public sealed class IdentityWebOptions
{
    /// <summary>A chave de configuração do endereço do front, a mesma em todo app da plataforma.</summary>
    public const string FrontendBaseUrlKey = "App:BaseUrl";

    /// <summary>Endereço público do front, sem barra no fim. Ex.: <c>https://app.suaempresa.com</c>.</summary>
    [Required]
    [Url]
    public string FrontendBaseUrl { get; set; } = "http://localhost:5173";

    /// <summary>
    /// Onde as rotas da API estão montadas (o grupo em que o app chama
    /// <see cref="IdentityEndpoints.MapFoundationIdentityEndpoints"/>). A volta do provedor e o cookie
    /// do cadastro em andamento ficam debaixo dele.
    /// </summary>
    [Required]
    [RegularExpression("^/[A-Za-z0-9/_-]*[A-Za-z0-9_-]$")]
    public string ApiPrefix { get; set; } = "/api/v1";

    internal string CallbackPath(string provider) => $"{ApiPrefix}/auth/external/{provider}/callback";

    internal string SignupPath => $"{ApiPrefix}/auth/signup";
}

/// <summary>
/// O provedor de login: o provedor de identidade (<c>Auth:Providers:{Auth:CentralProvider}</c>), por OIDC
/// (authorization code + PKCE, conduzido pela API). Senha, passkeys, MFA, Google e Microsoft ficam nele.
/// </summary>
/// <param name="AccountUrl">Central da conta no provedor (senha, passkeys, MFA), quando ele tem uma.</param>
/// <param name="EndSessionHint">Como dizer ao provedor qual sessão encerrar na saída.</param>
/// <param name="HomeUrl">A página inicial do ecossistema (os apps da pessoa), na raiz do provedor.</param>
/// <param name="EventSigningKey">Chave que assina o aviso de conta desativada (ver <see cref="AccountEvents"/>).</param>
internal sealed record ExternalProvider(
    string Key,
    string DisplayName,
    Func<ClaimsPrincipal, ExternalIdentityInfo?> ReadIdentity,
    string? AccountUrl = null,
    EndSessionHint EndSessionHint = EndSessionHint.IdToken,
    string? HomeUrl = null,
    string? EventSigningKey = null);

/// <summary>Como o app diz ao provedor, na saída, qual sessão encerrar.</summary>
public enum EndSessionHint
{
    /// <summary><c>id_token_hint</c>, o padrão do OIDC.</summary>
    IdToken = 0,

    /// <summary>
    /// <c>logout_hint</c> com o nome de login (<c>preferred_username</c>). O Zitadel v4 com Login v2
    /// só limpa a sessão da tela de login assim; com <c>id_token_hint</c>, a sessão termina, mas a
    /// tela de login continua oferecendo a conta antiga.
    /// </summary>
    LoginName = 1,
}

/// <summary>O provedor ligado nesta instalação (um só: o provedor de identidade).</summary>
internal sealed class ExternalProviderRegistry(ExternalProvider provider)
{
    public ExternalProvider Provider => provider;

    public ExternalProvider? Find(string key) =>
        string.Equals(provider.Key, key, StringComparison.Ordinal) ? provider : null;
}

/// <summary>A seção <c>Auth:Providers:{chave}</c>.</summary>
public sealed class ExternalProviderSettings
{
    public string ClientId { get; init; } = string.Empty;

    public string ClientSecret { get; init; } = string.Empty;

    /// <summary>Endereço do provedor de identidade (ex.: <c>https://id.example.com</c>).</summary>
    public string? Authority { get; init; }

    public string? DisplayName { get; init; }

    /// <summary>Central da conta no provedor, para a tela de configurações apontar para lá.</summary>
    public string? AccountUrl { get; init; }

    /// <summary>Chave que assina o aviso de conta desativada, bloqueada ou removida. Escrita pela plataforma.</summary>
    public string? EventSigningKey { get; init; }

    /// <summary>Exige HTTPS no endereço do provedor. Só desligue para um provedor local, em desenvolvimento.</summary>
    public bool RequireHttpsMetadata { get; init; } = true;

    /// <summary>Como indicar a sessão na saída (<c>IdToken</c> ou <c>LoginName</c>; o Zitadel usa <c>LoginName</c>).</summary>
    public EndSessionHint EndSessionHint { get; init; } = EndSessionHint.IdToken;

    /// <summary>
    /// Escopo que faz o provedor mandar a organização da pessoa (a empresa), quando ele pede um
    /// (no Zitadel, <c>urn:zitadel:iam:user:resourceowner</c>). Vazio não pede.
    /// </summary>
    public string? OrganizationScope { get; init; }

    /// <summary>Claim com o id da organização (<c>tid</c> no Microsoft Entra ID).</summary>
    public string OrganizationClaim { get; init; } = "org_id";

    /// <summary>
    /// Aceita como confirmado o e-mail de um provedor que não manda <c>email_verified</c> (o Microsoft Entra ID).
    /// Só ligue com a <c>Authority</c> de um diretório só (<c>.../&lt;tenant-id&gt;/v2.0</c>): com <c>common</c> ou
    /// <c>organizations</c>, o administrador de outro diretório escreve o e-mail que quiser e entraria como outra pessoa.
    /// </summary>
    public bool TrustEmail { get; init; }
}
