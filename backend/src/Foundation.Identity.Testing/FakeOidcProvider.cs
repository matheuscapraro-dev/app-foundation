using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Foundation.Identity.Testing;

/// <summary>
/// Um provedor de identidade de mentira, em memória: publica a configuração e a chave, e o endpoint de token
/// devolve um <c>id_token</c> assinado com os dados que a prova escolher. A API faz contra ele o que
/// faz contra o de verdade: state, nonce, PKCE, assinatura, emissor e audiência.
/// </summary>
/// <remarks>
/// Ligação na API de prova: <c>Auth:Providers:foundation:Authority</c> = <see cref="Issuer"/>,
/// <c>ClientId</c> e <c>ClientSecret</c> = as constantes daqui, e o provedor como
/// <c>BackchannelHttpHandler</c> e <c>Configuration</c> das opções OIDC.
/// </remarks>
public sealed class FakeOidcProvider : HttpMessageHandler
{
    public const string Issuer = "https://idp.test";
    public const string ClientId = "app-de-prova";
    public const string ClientSecret = "segredo-de-prova";

    private readonly RsaSecurityKey _key = new(RSA.Create(2048)) { KeyId = "test-key" };
    private readonly ConcurrentDictionary<string, PendingLogin> _codes = new();

    public FakeOidcProvider()
    {
        Configuration = new OpenIdConnectConfiguration
        {
            Issuer = Issuer,
            AuthorizationEndpoint = $"{Issuer}/authorize",
            TokenEndpoint = $"{Issuer}/token",
            EndSessionEndpoint = $"{Issuer}/end_session",
        };
        Configuration.SigningKeys.Add(_key);
    }

    public OpenIdConnectConfiguration Configuration { get; }

    /// <summary>Quando ligado, o <c>id_token</c> vem assinado por outra chave (a API deve recusar).</summary>
    public bool SignWithWrongKey { get; set; }

    /// <summary>O cliente a quem os access tokens são emitidos quando a prova não diz outro.</summary>
    public string AccessTokenClient { get; set; } = "agente-de-prova";

    /// <summary>
    /// Os dados de uma pessoa como o provedor de identidade manda no <c>id_token</c>. O <c>sub</c> sai do e-mail,
    /// para a mesma pessoa voltar com o mesmo id.
    /// </summary>
    public static Dictionary<string, object> Person(
        string email,
        bool emailVerified = true,
        string? subject = null,
        string? sid = null,
        string name = "Pessoa de Prova") => new()
    {
        ["sub"] = subject ?? $"foundation-{email.ToLowerInvariant()}",
        ["email"] = email,
        ["email_verified"] = emailVerified,
        ["name"] = name,
        ["sid"] = sid ?? $"sid-{Guid.NewGuid():N}",
        ["preferred_username"] = $"login-{email.ToLowerInvariant()}",
    };

    /// <summary>
    /// "A pessoa entrou no provedor": guarda quem ela é para o código que volta na URL. O nonce e o
    /// code_challenge vêm do pedido de autorização que a API montou.
    /// </summary>
    public string Authorize(Uri authorizeUrl, IReadOnlyDictionary<string, object> claims)
    {
        var query = QueryHelpers.ParseQuery(authorizeUrl.Query);
        var code = Guid.NewGuid().ToString("N");
        _codes[code] = new PendingLogin(query["nonce"]!, query["code_challenge"]!, query["redirect_uri"]!, claims);
        return code;
    }

    /// <summary>
    /// O login inteiro, como o navegador faria: começa na API, "entra" aqui e volta pela URL de
    /// retorno. Devolve o redirecionamento final da API para o front.
    /// </summary>
    /// <param name="browser">Cliente com cookies (o "navegador"), sem seguir redirecionamentos.</param>
    /// <param name="startQuery">Ex.: <c>?intent=signup</c>.</param>
    public async Task<HttpResponseMessage> SignInAsync(
        HttpClient browser,
        IReadOnlyDictionary<string, object> claims,
        string startQuery = "",
        string providerKey = "foundation",
        string apiPrefix = "/api/v1",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(browser);
        var start = await browser.GetAsync($"{apiPrefix}/auth/external/{providerKey}/start{startQuery}", cancellationToken);
        var authorize = start.StatusCode == HttpStatusCode.Redirect && start.Headers.Location is { } location
            ? location
            : throw new InvalidOperationException($"O começo do login devolveu {(int)start.StatusCode}, não um redirecionamento ao provedor de identidade.");
        var state = QueryHelpers.ParseQuery(authorize.Query)["state"].ToString();
        var code = Authorize(authorize, claims);

        var callback = await browser.GetAsync(
            $"{apiPrefix}/auth/external/{providerKey}/callback?code={code}&state={Uri.EscapeDataString(state)}",
            cancellationToken);
        return callback.StatusCode == HttpStatusCode.Redirect
            ? callback
            : throw new InvalidOperationException($"A volta do login devolveu {(int)callback.StatusCode}, não um redirecionamento ao front.");
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsoluteUri != Configuration.TokenEndpoint)
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
        if (!_codes.TryRemove(form["code"].ToString(), out var pending)
            || form["client_id"] != ClientId
            || form["client_secret"] != ClientSecret
            || form["redirect_uri"] != pending.RedirectUri
            || Challenge(form["code_verifier"].ToString()) != pending.CodeChallenge)
        {
            return Json(HttpStatusCode.BadRequest, new { error = "invalid_grant" });
        }

        var claims = new Dictionary<string, object>(pending.Claims) { ["nonce"] = pending.Nonce };
        var idToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = ClientId,
            Claims = claims,
            IssuedAt = DateTime.UtcNow,
            NotBefore = DateTime.UtcNow.AddMinutes(-1),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = Signing(SignWithWrongKey),
        });

        return Json(HttpStatusCode.OK, new { access_token = "nao-usado", token_type = "Bearer", expires_in = 300, id_token = idToken });
    }

    /// <summary>
    /// Um aviso de logout back-channel, como o provedor mandaria. Os parâmetros servem para as provas
    /// forjarem avisos que precisam ser recusados.
    /// </summary>
    public string LogoutToken(
        string? sid,
        string? subject,
        string audience = ClientId,
        bool withNonce = false,
        bool signWithWrongKey = false,
        bool withEvent = true,
        DateTime? issuedAt = null)
    {
        var claims = new Dictionary<string, object> { ["jti"] = Guid.NewGuid().ToString() };
        if (sid is not null)
        {
            claims["sid"] = sid;
        }

        if (subject is not null)
        {
            claims["sub"] = subject;
        }

        if (withEvent)
        {
            claims["events"] = new Dictionary<string, object> { ["http://schemas.openid.net/event/backchannel-logout"] = new Dictionary<string, object>() };
        }

        if (withNonce)
        {
            claims["nonce"] = "nao-deveria-estar-aqui";
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = issuedAt ?? DateTime.UtcNow,
            NotBefore = (issuedAt ?? DateTime.UtcNow).AddMinutes(-1),
            Expires = DateTime.UtcNow.AddMinutes(2),
            SigningCredentials = Signing(signWithWrongKey),
            TokenType = "logout+jwt",
        });
    }

    /// <summary>
    /// Um access token JWT, como o provedor de identidade emite para quem pede a audiência de um app (um agente na
    /// troca de token, ou um cliente MCP).
    /// </summary>
    /// <param name="clientId">O cliente a quem o token foi emitido; nulo = <see cref="AccessTokenClient"/>.</param>
    /// <param name="extraClaims">Somadas por cima (inclusive um <c>client_id</c> diferente ou vazio).</param>
    public string AccessToken(
        string subject,
        string audience,
        string? clientId = null,
        bool signWithWrongKey = false,
        IReadOnlyDictionary<string, object>? extraClaims = null,
        DateTime? expires = null)
    {
        var claims = new Dictionary<string, object> { ["client_id"] = clientId ?? AccessTokenClient };
        foreach (var (name, value) in extraClaims ?? new Dictionary<string, object>())
        {
            claims[name] = value;
        }

        claims["sub"] = subject;
        claims["jti"] = Guid.NewGuid().ToString();
        var expiresAt = expires ?? DateTime.UtcNow.AddMinutes(5);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = expiresAt.AddMinutes(-10),
            NotBefore = expiresAt.AddMinutes(-10),
            Expires = expiresAt,
            SigningCredentials = Signing(signWithWrongKey),
        });
    }

    private SigningCredentials Signing(bool wrongKey) => new(
        wrongKey ? new RsaSecurityKey(RSA.Create(2048)) { KeyId = _key.KeyId } : _key,
        SecurityAlgorithms.RsaSha256);

    private static string Challenge(string verifier) =>
        Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
    };

    private sealed record PendingLogin(
        string Nonce,
        string CodeChallenge,
        string RedirectUri,
        IReadOnlyDictionary<string, object> Claims);
}
