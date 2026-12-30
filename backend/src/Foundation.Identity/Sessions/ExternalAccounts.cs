using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Acha a conta de quem acabou de provar a identidade num provedor externo. A regra que protege
/// contra tomada de conta mora aqui: uma conta existente só é vinculada pelo e-mail quando o
/// provedor garante que a pessoa é dona dele.
/// </summary>
internal static class ExternalAccounts
{
    /// <returns>A conta (já vinculada), nula se não há conta nenhuma, ou um erro.</returns>
    public static async Task<Result<User?>> FindAccountAsync(
        this IIdentityDbContext db,
        ExternalIdentityInfo identity,
        SecurityLog securityLog,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var linked = await db.FindByExternalIdentityAsync(identity, cancellationToken);
        if (linked is not null)
        {
            if (!linked.IsActive)
            {
                return AuthErrors.AccountDisabled;
            }

            linked.FindExternalIdentity(identity.Provider, identity.Subject)!.MarkUsed(now);
            return linked;
        }

        if (identity.Email is not { Length: > 0 } email)
        {
            return Result<User?>.Success(null);
        }

        var normalized = User.NormalizeEmail(email);
        var byEmail = await db.Users
            .Include(user => user.ExternalIdentities)
            .FirstOrDefaultAsync(user => user.Email == normalized, cancellationToken);
        if (byEmail is null)
        {
            return Result<User?>.Success(null);
        }

        if (!identity.EmailVerified)
        {
            return AuthErrors.LinkRequired;
        }

        if (!byEmail.IsActive)
        {
            return AuthErrors.AccountDisabled;
        }

        var link = byEmail.LinkExternalIdentity(identity, now);
        if (link.IsFailure)
        {
            return link.Error;
        }

        // O provedor provou o e-mail agora: uma conta por senha ainda pendente fica confirmada.
        byEmail.VerifyEmail(now);
        byEmail.FindExternalIdentity(identity.Provider, identity.Subject)!.MarkUsed(now);
        securityLog.Record(SecurityEventTypes.IdentityLinked, byEmail.Id, tenantId: null, $"{identity.Provider}:auto");
        return byEmail;
    }

    public static Task<User?> FindByExternalIdentityAsync(
        this IIdentityDbContext db,
        ExternalIdentityInfo identity,
        CancellationToken cancellationToken) =>
        db.Users
            .Include(user => user.ExternalIdentities)
            .FirstOrDefaultAsync(
                user => user.ExternalIdentities.Any(linked =>
                    linked.Provider == identity.Provider && linked.Subject == identity.Subject),
                cancellationToken);

    public static Task<User?> FindUserWithIdentitiesAsync(this IIdentityDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.Users
            .Include(user => user.ExternalIdentities)
            .FirstOrDefaultAsync(user => user.Id == userId, cancellationToken);

    public static Task<bool> EmailInUseAsync(this IIdentityDbContext db, string email, CancellationToken cancellationToken)
    {
        var normalized = User.NormalizeEmail(email);
        return db.Users.AnyAsync(user => user.Email == normalized, cancellationToken);
    }
}
