using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Web;

namespace Foundation.Identity.AspNetCore;

public static class SessionAuthenticationDefaults
{
    public const string Scheme = "Session";
}

/// <summary>As claims de quem está logado, iguais na sessão do navegador e no token de agentes.</summary>
public static class IdentityClaims
{
    public const string UserId = "sub";
    public const string TenantId = "tenant_id";
    public const string SessionId = "sid";
    public const string Role = "role";
    public const string AuthenticatedAt = "auth_time";
}

/// <summary>
/// Autentica pelo cookie de sessão. O cookie carrega só um token opaco; quem é o usuário, de qual
/// empresa e com qual papel vem do banco (com cache curto), então revogar a sessão vale na hora.
/// </summary>
internal sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionManager sessions,
    IOptions<AuthOptions> authOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private readonly SessionSettings _session = authOptions.Value.Session;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(SessionCookie.NameFor(_session), out var token) || string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        var session = await sessions.ValidateAsync(token, Context.RequestAborted);
        if (session is null)
        {
            return AuthenticateResult.Fail("Sessão inválida ou expirada.");
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(IdentityClaims.UserId, session.UserId.ToString()),
                new Claim(IdentityClaims.TenantId, session.TenantId.ToString()),
                new Claim(IdentityClaims.SessionId, session.SessionId.ToString()),
                new Claim(IdentityClaims.Role, session.Role.ToString()),
                new Claim(IdentityClaims.AuthenticatedAt, session.AuthenticatedAt.ToString("O", CultureInfo.InvariantCulture)),
            ],
            Scheme.Name,
            IdentityClaims.UserId,
            IdentityClaims.Role);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        // Cookie presente mas recusado: apaga para o navegador não ficar reenviando uma sessão morta.
        if (Request.Cookies.ContainsKey(SessionCookie.NameFor(_session)))
        {
            SessionCookie.Delete(Response, _session);
        }

        await Context.WriteProblemAsync(StatusCodes.Status401Unauthorized, AuthErrors.NotAuthenticated.Code, AuthErrors.NotAuthenticated.Message);
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        Context.WriteProblemAsync(StatusCodes.Status403Forbidden, HttpErrorCodes.Forbidden, "Você não tem permissão para fazer isso.");
}

public static class SessionCookie
{
    /// <summary>
    /// Com HTTPS usa o prefixo <c>__Host-</c>: o navegador só aceita o cookie se ele for Secure,
    /// Path=/ e sem Domain, o que impede um subdomínio de sobrescrevê-lo.
    /// </summary>
    public static string NameFor(SessionSettings options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.SecureCookie ? $"__Host-{options.CookieName}" : options.CookieName;
    }

    public static void Append(HttpResponse response, SessionSettings options, IssuedSession session)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(session);
        response.Cookies.Append(NameFor(options), session.Token, Build(options, session.CookieExpiresAt));
    }

    public static void Delete(HttpResponse response, SessionSettings options)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(NameFor(options), Build(options, expires: null));
    }

    private static CookieOptions Build(SessionSettings options, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = options.SecureCookie,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expires,
        IsEssential = true,
    };
}

/// <summary>
/// Quem está logado na requisição, lido das claims (<see cref="IdentityClaims"/>). Fora de uma
/// requisição (ex.: outbox) tudo vem nulo. O app pode herdar para somar a interface dele.
/// </summary>
public class HttpSessionUser(IHttpContextAccessor accessor) : ISessionUser, IClientInfo
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    public Guid? UserId => GetGuid(IdentityClaims.UserId);

    public Guid? TenantId => GetGuid(IdentityClaims.TenantId);

    public Guid? SessionId => GetGuid(IdentityClaims.SessionId);

    public Role? Role => Enum.TryParse<Role>(User?.FindFirstValue(IdentityClaims.Role), out var role) ? role : null;

    public DateTimeOffset? AuthenticatedAt =>
        DateTimeOffset.TryParse(
            User?.FindFirstValue(IdentityClaims.AuthenticatedAt),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var value)
            ? value
            : null;

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => accessor.HttpContext?.Request.Headers.UserAgent.ToString();

    private Guid? GetGuid(string claimType) =>
        Guid.TryParse(User?.FindFirstValue(claimType), out var value) ? value : null;
}

/// <summary>As permissões vêm do papel da sessão, pelo mapa do app (<see cref="IRolePermissions"/>).</summary>
internal sealed class RolePermissionEvaluator(IRolePermissions permissions) : IPermissionEvaluator
{
    public bool HasPermission(ClaimsPrincipal user, string permission) =>
        Enum.TryParse<Role>(user.FindFirstValue(IdentityClaims.Role), out var role)
        && permissions.For(role).Contains(permission);
}
