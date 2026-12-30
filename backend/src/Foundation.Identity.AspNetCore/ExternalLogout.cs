using System.Text.Json;
using Mediator;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Foundation.Identity.AspNetCore;

/// <summary>
/// Saída coordenada com o provedor de identidade (OIDC):
/// <list type="bullet">
/// <item><b>Back-channel</b>: o provedor avisa, servidor para servidor, que uma sessão dele
/// terminou (a pessoa saiu em outro app, ou foi desligada); o app encerra as sessões dele que
/// nasceram dela. Não depende de o navegador estar aberto.</item>
/// <item><b>Iniciada pelo app</b>: quem sai do app também sai do provedor (com o id_token do
/// login como dica, para o provedor não perguntar qual conta), e o provedor avisa os outros apps.</item>
/// </list>
/// </summary>
internal sealed partial class ExternalLogout(
    ExternalProviderRegistry registry,
    IOptionsMonitor<OpenIdConnectOptions> oidcOptions,
    FrontLinks links,
    ISender sender,
    ILogger<ExternalLogout> logger)
{
    private const string LogoutEvent = "http://schemas.openid.net/event/backchannel-logout";
    private static readonly JsonWebTokenHandler TokenHandler = new();

    /// <summary>
    /// Recebe o <c>logout_token</c> (OpenID Connect Back-Channel Logout 1.0). Responde 200 quando
    /// aceitou o aviso (mesmo sem sessão para encerrar) e 400 quando o token não vale.
    /// Reapresentar o mesmo aviso só encerra de novo o que já está encerrado.
    /// </summary>
    public async Task<IResult> ReceiveAsync(string provider, HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (registry.Find(provider) is null)
        {
            return TypedResults.NotFound();
        }

        if (!http.Request.HasFormContentType)
        {
            return TypedResults.BadRequest();
        }

        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        var logoutToken = form["logout_token"].ToString();
        if (logoutToken.Length is 0 or > 16_384)
        {
            return TypedResults.BadRequest();
        }

        var options = oidcOptions.Get(provider);
        var configuration = await options.ConfigurationManager!.GetConfigurationAsync(http.RequestAborted);
        var validation = new TokenValidationParameters
        {
            ValidIssuer = configuration.Issuer,
            ValidAudience = options.ClientId,
            IssuerSigningKeys = configuration.SigningKeys,
            ValidateLifetime = true,
            RequireExpirationTime = false,
            ClockSkew = TimeSpan.FromMinutes(2),
        };

        var result = await TokenHandler.ValidateTokenAsync(logoutToken, validation);
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token || !IsLogoutToken(token))
        {
            LogRejected(result.Exception, provider);
            return TypedResults.BadRequest();
        }

        token.TryGetPayloadValue<string>("sid", out var sid);
        token.TryGetPayloadValue<string>("sub", out var subject);
        // O iat vem em segundos inteiros: o segundo inteiro conta, senão uma sessão criada no mesmo
        // segundo do aviso pareceria mais nova que ele.
        var issuedAt = token.IssuedAt == DateTime.MinValue
            ? DateTimeOffset.UtcNow
            : new DateTimeOffset(token.IssuedAt, TimeSpan.Zero).AddSeconds(1);

        var ended = await sender.Send(new EndExternalSession.Command(provider, sid, subject, issuedAt), http.RequestAborted);
        if (ended.IsFailure)
        {
            return TypedResults.BadRequest();
        }

        LogAccepted(provider, ended.Value);
        return TypedResults.Ok();
    }

    /// <summary>
    /// Endereço do provedor que encerra a sessão dele e devolve a pessoa ao login do app. Nulo se o
    /// provedor não tiver saída (aí a pessoa só sai do app).
    /// </summary>
    public async Task<string?> EndSessionUrlAsync(string provider, string? idTokenHint, CancellationToken cancellationToken)
    {
        if (registry.Find(provider) is not { } registered)
        {
            return null;
        }

        var options = oidcOptions.Get(provider);
        var configuration = await options.ConfigurationManager!.GetConfigurationAsync(cancellationToken);
        if (string.IsNullOrEmpty(configuration.EndSessionEndpoint))
        {
            return null;
        }

        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = options.ClientId,
            ["post_logout_redirect_uri"] = links.App(FrontLinks.SignedOut),
        };
        if (idTokenHint is { Length: > 0 })
        {
            // O id_token é nosso (guardado no login, já validado): aqui só se lê, sem validar de novo.
            if (registered.EndSessionHint == EndSessionHint.LoginName)
            {
                if (new JsonWebToken(idTokenHint).TryGetPayloadValue<string>("preferred_username", out var loginName))
                {
                    parameters["logout_hint"] = loginName;
                }
            }
            else
            {
                parameters["id_token_hint"] = idTokenHint;
            }
        }

        return QueryHelpers.AddQueryString(configuration.EndSessionEndpoint, parameters);
    }

    /// <summary>Um logout token tem o evento de back-channel e nunca tem nonce (que é de id_token).</summary>
    private static bool IsLogoutToken(JsonWebToken token) =>
        token.TryGetPayloadValue<JsonElement>("events", out var events)
        && events.ValueKind == JsonValueKind.Object
        && events.TryGetProperty(LogoutEvent, out _)
        && !token.TryGetPayloadValue<string>("nonce", out _)
        && (token.TryGetPayloadValue<string>("sid", out _) || token.TryGetPayloadValue<string>("sub", out _));

    [LoggerMessage(EventId = 1110, Level = LogLevel.Warning, Message = "Aviso de logout de {Provider} recusado")]
    private partial void LogRejected(Exception? exception, string provider);

    [LoggerMessage(EventId = 1111, Level = LogLevel.Information, Message = "Aviso de logout de {Provider}: {Ended} sessões encerradas")]
    private partial void LogAccepted(string provider, int ended);
}
