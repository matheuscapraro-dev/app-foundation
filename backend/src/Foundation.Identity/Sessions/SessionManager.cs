using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Foundation.Application;

namespace Foundation.Identity;

public sealed record SessionIdentity(
    Guid SessionId,
    Guid UserId,
    Guid TenantId,
    Role Role,
    DateTimeOffset AuthenticatedAt);

public sealed record IssuedSession(string Token, DateTimeOffset CookieExpiresAt);

/// <summary>De que login uma sessão nasceu: como, quando e de qual sessão no provedor de identidade.</summary>
public sealed record SessionOrigin(string AuthMethod, DateTimeOffset AuthenticatedAt, ExternalSession ExternalSession);

/// <summary>
/// Ciclo de vida das sessões de login: emitir, validar (com cache curto) e revogar.
/// A validação é o caminho quente (roda em toda requisição autenticada).
/// </summary>
public sealed class SessionManager(
    IIdentityDbContext db,
    IMemoryCache cache,
    TimeProvider timeProvider,
    IOptions<AuthOptions> options,
    IClientInfo clientInfo)
{
    private const int MaxTokenLength = 128;

    private readonly SessionSettings _options = options.Value.Session;

    /// <summary>Adiciona a sessão ao contexto; quem chama é responsável pelo SaveChanges.</summary>
    public IssuedSession Issue(
        Guid userId,
        Guid tenantId,
        string authMethod,
        DateTimeOffset authenticatedAt,
        ExternalSession? externalSession = null)
    {
        var token = SecretToken.Generate();
        var session = Session.Start(
            userId,
            tenantId,
            authMethod,
            authenticatedAt,
            SecretToken.Hash(token),
            timeProvider.GetUtcNow(),
            _options.IdleTimeout,
            _options.AbsoluteLifetime,
            clientInfo.IpAddress,
            clientInfo.UserAgent,
            externalSession);

        db.Sessions.Add(session);
        return new IssuedSession(token, session.AbsoluteExpiresAt);
    }

    public async Task<SessionIdentity?> ValidateAsync(string token, CancellationToken cancellationToken)
    {
        if (token.Length is 0 or > MaxTokenLength)
        {
            return null;
        }

        var tokenHash = SecretToken.Hash(token);
        var cacheKey = CacheKey(tokenHash);
        if (cache.TryGetValue(cacheKey, out SessionIdentity? cached))
        {
            return cached;
        }

        // O papel vem do vínculo com a empresa da sessão: mudar o papel ou remover a pessoa da
        // empresa vale na próxima validação, sem precisar achar e revogar as sessões dela.
        var now = timeProvider.GetUtcNow();
        var row = await (
            from session in db.Sessions.AsNoTracking()
            join user in db.Users.AsNoTracking() on session.UserId equals user.Id
            join membership in db.Memberships.AsNoTracking()
                on new { session.UserId, session.TenantId } equals new { membership.UserId, membership.TenantId }
            where session.TokenHash == tokenHash
                && session.RevokedAt == null
                && session.ExpiresAt > now
                && user.IsActive
            select new
            {
                session.Id,
                session.UserId,
                session.TenantId,
                membership.Role,
                session.AuthenticatedAt,
                session.LastSeenAt,
                session.AbsoluteExpiresAt,
            })
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .FirstOrDefaultAsync(cancellationToken);

        // Só sessões válidas entram no cache: tokens aleatórios de um atacante não ocupam memória.
        if (row is null)
        {
            return null;
        }

        if (now - row.LastSeenAt >= _options.TouchInterval)
        {
            var expiresAt = Session.SlideExpiry(now, _options.IdleTimeout, row.AbsoluteExpiresAt);
            await db.Sessions
                .Where(session => session.Id == row.Id)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(session => session.LastSeenAt, now)
                        .SetProperty(session => session.ExpiresAt, expiresAt),
                    cancellationToken);
        }

        var identity = new SessionIdentity(row.Id, row.UserId, row.TenantId, row.Role, row.AuthenticatedAt);
        cache.Set(cacheKey, identity, _options.CacheDuration);
        return identity;
    }

    /// <summary>
    /// A origem da sessão, para a sessão nova da mesma pessoa (outra empresa, convite aceito)
    /// continuar o mesmo login. Sem a sessão do provedor de identidade, sair do app não sairia de lá, e o próximo
    /// "Entrar" voltaria sozinho para a conta antiga.
    /// </summary>
    public Task<SessionOrigin?> FindOriginAsync(Guid sessionId, CancellationToken cancellationToken) =>
        db.Sessions.AsNoTracking()
            .Where(session => session.Id == sessionId)
            .Select(session => new SessionOrigin(
                session.AuthMethod,
                session.AuthenticatedAt,
                new ExternalSession(session.ExternalSessionId, session.ExternalIdTokenHint)))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task RevokeAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await db.Sessions.FirstOrDefaultAsync(candidate => candidate.Id == sessionId, cancellationToken);
        if (session is null)
        {
            return;
        }

        session.Revoke(timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey(session.TokenHash));
    }

    /// <summary>
    /// Encerra todas as sessões ativas da pessoa (troca ou redefinição de senha, "sair de todos"),
    /// menos <paramref name="exceptSessionId"/>; com <paramref name="tenantId"/>, só as daquela empresa
    /// (pessoa removida da equipe). Grava na hora, fora da transação de quem chama.
    /// </summary>
    /// <returns>Quantas sessões foram encerradas.</returns>
    public async Task<int> RevokeAllAsync(
        Guid userId,
        Guid? exceptSessionId,
        CancellationToken cancellationToken,
        Guid? tenantId = null)
    {
        var now = timeProvider.GetUtcNow();
        var sessions = db.Sessions.Where(session => session.UserId == userId
            && session.RevokedAt == null
            && session.ExpiresAt > now
            && session.Id != exceptSessionId
            && (tenantId == null || session.TenantId == tenantId));

        var hashes = await sessions.Select(session => session.TokenHash).ToListAsync(cancellationToken);
        var revoked = await sessions.ExecuteUpdateAsync(
            setters => setters.SetProperty(session => session.RevokedAt, now),
            cancellationToken);

        foreach (var hash in hashes)
        {
            cache.Remove(CacheKey(hash));
        }

        return revoked;
    }

    /// <summary>
    /// Encerra as sessões que nasceram de uma sessão do provedor de identidade (<paramref name="externalSessionId"/>)
    /// ou, sem ela, todas as da pessoa que entraram por esse provedor; só as criadas até
    /// <paramref name="createdUntil"/>.
    /// </summary>
    /// <returns>Quantas sessões foram encerradas.</returns>
    public async Task<int> RevokeExternalAsync(
        string provider,
        string? externalSessionId,
        Guid? userId,
        DateTimeOffset createdUntil,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(externalSessionId) && userId is null)
        {
            return 0;
        }

        var now = timeProvider.GetUtcNow();
        var sessions = db.Sessions.Where(session => session.AuthMethod == provider
            && session.RevokedAt == null
            && session.ExpiresAt > now
            && session.CreatedAt <= createdUntil);
        sessions = string.IsNullOrEmpty(externalSessionId)
            ? sessions.Where(session => session.UserId == userId)
            : sessions.Where(session => session.ExternalSessionId == externalSessionId);

        var hashes = await sessions.Select(session => session.TokenHash).ToListAsync(cancellationToken);
        var revoked = await sessions.ExecuteUpdateAsync(
            setters => setters.SetProperty(session => session.RevokedAt, now),
            cancellationToken);

        foreach (var hash in hashes)
        {
            cache.Remove(CacheKey(hash));
        }

        return revoked;
    }

    /// <summary>
    /// Tira as sessões da pessoa do cache desta instância, para uma mudança de papel valer já na
    /// próxima requisição. Nas outras instâncias vale quando o cache vencer.
    /// </summary>
    public async Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var hashes = await db.Sessions
            .Where(session => session.UserId == userId && session.RevokedAt == null && session.ExpiresAt > now)
            .Select(session => session.TokenHash)
            .ToListAsync(cancellationToken);

        foreach (var hash in hashes)
        {
            cache.Remove(CacheKey(hash));
        }
    }

    private static string CacheKey(string tokenHash) => $"session:{tokenHash}";
}
