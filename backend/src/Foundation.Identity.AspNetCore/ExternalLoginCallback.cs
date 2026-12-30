using System.Text.Json;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Identity.AspNetCore;

/// <summary>
/// O que a API guarda entre o começo do login externo e a volta do provedor. Viaja dentro do
/// <c>state</c> do OIDC, protegido (cifrado e assinado) pelo Data Protection.
/// </summary>
internal static class ExternalLoginItems
{
    public const string ReturnTo = "px.return_to";
    public const string Invitation = "px.invitation";

    /// <summary>Só para o caminho até o provedor (não volta): prompt e e-mail sugerido.</summary>
    public const string Prompt = "px.prompt";
    public const string LoginHint = "px.login_hint";

    /// <summary>Guardado na volta (depois de validado) só para chegar até a sessão do app.</summary>
    public const string IdToken = "px.id_token";
}

/// <summary>
/// A volta do provedor, já com o token validado (assinatura, emissor, audiência, nonce, PKCE):
/// decide o que fazer pelo caso de uso e manda a pessoa para a tela certa do front.
/// </summary>
internal static class ExternalLoginCallback
{
    public static async Task OnTicketReceivedAsync(TicketReceivedContext context)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        var links = services.GetRequiredService<FrontLinks>();
        var items = context.Properties?.Items ?? new Dictionary<string, string?>();
        items.TryGetValue(ExternalLoginItems.ReturnTo, out var returnTo);
        items.TryGetValue(ExternalLoginItems.Invitation, out var invitation);
        context.HandleResponse();

        var provider = services.GetRequiredService<ExternalProviderRegistry>().Find(context.Scheme.Name);
        var identity = context.Principal is { } principal ? provider?.ReadIdentity(principal) : null;
        if (identity is null)
        {
            http.Response.Redirect(links.Failure(ExternalLoginErrors.Failed, invitation));
            return;
        }

        // Quem volta do provedor de identidade entra como a conta que escolheu lá: a sessão que este navegador
        // tinha (outra conta, numa troca) termina, mesmo que a nova não tenha acesso.
        await EndPreviousSessionAsync(http);

        items.TryGetValue(ExternalLoginItems.IdToken, out var idToken);
        var externalSession = new ExternalSession(context.Principal?.FindFirst("sid")?.Value, idToken);
        var result = await services.GetRequiredService<ISender>().Send(
            new CompleteExternalLogin.Command(identity, invitation, externalSession),
            http.RequestAborted);
        if (result.IsFailure)
        {
            http.Response.Redirect(links.Failure(result.Error.Code, invitation));
            return;
        }

        var authOptions = services.GetRequiredService<IOptions<AuthOptions>>().Value;
        switch (result.Value.Outcome)
        {
            case ExternalLoginOutcome.SignedIn:
                SessionCookie.Append(http.Response, authOptions.Session, result.Value.Session!.Session);
                http.Response.Redirect(links.App(returnTo));
                break;
            case ExternalLoginOutcome.SignupRequired:
                services.GetRequiredService<ExternalSignupTicket>().Write(http.Response, new PendingExternalSignup(identity, externalSession));
                http.Response.Redirect(links.App(FrontLinks.FinishSignup));
                break;
            default:
                http.Response.Redirect(links.Failure(ExternalLoginErrors.Failed, invitation));
                break;
        }
    }

    private static async Task EndPreviousSessionAsync(HttpContext http)
    {
        var settings = http.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value.Session;
        if (!http.Request.Cookies.TryGetValue(SessionCookie.NameFor(settings), out var token) || string.IsNullOrEmpty(token))
        {
            return;
        }

        var sessions = http.RequestServices.GetRequiredService<SessionManager>();
        if (await sessions.ValidateAsync(token, http.RequestAborted) is { } previous)
        {
            await sessions.RevokeAsync(previous.SessionId, http.RequestAborted);
        }

        SessionCookie.Delete(http.Response, settings);
    }

    /// <summary>
    /// A pessoa desistiu na tela do provedor, o estado expirou ou o token não passou na validação:
    /// volta para o login com um código, sem detalhe técnico.
    /// </summary>
    public static Task OnRemoteFailureAsync(RemoteFailureContext context)
    {
        var services = context.HttpContext.RequestServices;
        var links = services.GetRequiredService<FrontLinks>();
        var items = context.Properties?.Items;
        string? invitation = null;
        items?.TryGetValue(ExternalLoginItems.Invitation, out invitation);

        var cancelled = string.Equals(context.Request.Query["error"], "access_denied", StringComparison.Ordinal);
        var code = cancelled ? ExternalLoginErrors.Cancelled : ExternalLoginErrors.Failed;
        ExternalLoginLog.Failed(
            services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ExternalLoginCallback)),
            context.Failure,
            context.Scheme.Name);

        context.HandleResponse();
        context.Response.Redirect(links.Failure(code, invitation));
        return Task.CompletedTask;
    }
}

internal static partial class ExternalLoginLog
{
    [LoggerMessage(EventId = 1100, Level = LogLevel.Warning, Message = "Login externo por {Provider} falhou")]
    public static partial void Failed(ILogger logger, Exception? exception, string provider);
}

/// <summary>Códigos de erro do login externo que não vêm de um caso de uso.</summary>
public static class ExternalLoginErrors
{
    public const string Failed = "auth.external_failed";
    public const string Cancelled = "auth.external_cancelled";
}

/// <summary>
/// Endereços do front para onde a API manda a pessoa ao fim do login externo. Os caminhos são os
/// das telas padrão da plataforma: <c>/login</c>, <c>/invite</c>, <c>/no-access</c> e
/// <c>/signup/finish</c>.
/// </summary>
internal sealed class FrontLinks(IOptions<IdentityWebOptions> options)
{
    public const string FinishSignup = "/signup/finish";
    public const string SignedOut = "/login?reason=signed_out";

    private static readonly HashSet<string> WithoutAccess = new(StringComparer.Ordinal)
    {
        AuthErrors.SignupDisabled.Code,
        AuthErrors.NoMembership.Code,
    };

    /// <summary>Só caminhos internos: um <c>returnTo</c> para outro site viraria redirecionamento aberto.</summary>
    public string App(string? path)
    {
        var safe = path is { Length: > 0 } && path[0] == '/' && !path.StartsWith("//", StringComparison.Ordinal) && !path.Contains('\\', StringComparison.Ordinal)
            ? path
            : "/";
        return $"{options.Value.FrontendBaseUrl.TrimEnd('/')}{safe}";
    }

    /// <summary>
    /// A tela de onde a pessoa saiu (o convite ou o login) ou, para quem entrou mas não está em
    /// nenhuma empresa, a tela "sem acesso".
    /// </summary>
    public string Failure(string code, string? invitation)
    {
        var path = invitation is { Length: > 0 }
            ? QueryHelpers.AddQueryString("/invite", new Dictionary<string, string?> { ["token"] = invitation, ["error"] = code })
            : WithoutAccess.Contains(code)
                ? "/no-access"
                : QueryHelpers.AddQueryString("/login", "error", code);
        return App(path);
    }
}

/// <summary>O que fica guardado entre o primeiro login por provedor e o nome da empresa.</summary>
internal sealed record PendingExternalSignup(ExternalIdentityInfo Identity, ExternalSession? ExternalSession);

/// <summary>
/// Quem entrou por um provedor pela primeira vez, sem convite, ainda não tem empresa. A identidade
/// já validada fica num cookie protegido (cifrado, assinado, com prazo) até a pessoa informar o
/// nome da empresa; o front nunca a vê nem pode forjá-la. Com o id_token dentro, o bilhete passa fácil
/// dos 4 KB que o navegador aceita por cookie (e o navegador descarta calado): ele vai em pedaços
/// (<c>_signupC1</c>, <c>_signupC2</c>...), remontados na leitura.
/// </summary>
internal sealed class ExternalSignupTicket(
    IDataProtectionProvider dataProtection,
    IOptions<AuthOptions> options,
    IOptions<IdentityWebOptions> web,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private readonly ChunkingCookieManager _cookies = new();

    private readonly ITimeLimitedDataProtector _protector =
        dataProtection.CreateProtector("Foundation.Identity.ExternalSignup.v1").ToTimeLimitedDataProtector();

    /// <summary>O nome do cookie de sessão com <c>_signup</c> no fim.</summary>
    public string CookieName => $"{options.Value.Session.CookieName}_signup";

    public void Write(HttpResponse response, PendingExternalSignup pending) =>
        _cookies.AppendResponseCookie(
            response.HttpContext,
            CookieName,
            _protector.Protect(JsonSerializer.Serialize(pending), Lifetime),
            BuildCookie(timeProvider.GetUtcNow() + Lifetime));

    public PendingExternalSignup? Read(HttpRequest request)
    {
        var value = _cookies.GetRequestCookie(request.HttpContext, CookieName);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PendingExternalSignup>(_protector.Unprotect(value));
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            // Vencido ou adulterado: tanto faz, a pessoa recomeça o login.
            return null;
        }
    }

    public void Delete(HttpResponse response) =>
        _cookies.DeleteCookie(response.HttpContext, CookieName, BuildCookie(expires: null));

    private CookieOptions BuildCookie(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = options.Value.Session.SecureCookie,
        SameSite = SameSiteMode.Lax,
        Path = web.Value.SignupPath,
        Expires = expires,
        IsEssential = true,
    };
}
