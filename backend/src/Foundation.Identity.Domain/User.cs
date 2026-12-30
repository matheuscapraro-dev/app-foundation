using Foundation.Domain;


namespace Foundation.Identity;

/// <summary>
/// A pessoa, acima das empresas. Entra pelo provedor de identidade (a conta, a senha e o MFA ficam lá) e
/// participa de uma ou mais empresas por <see cref="Membership"/>. Não é <c>ITenantOwned</c> de
/// propósito: a mesma conta atende várias empresas, e o login acontece antes de saber qual.
/// </summary>
public sealed class User : AggregateRoot, IAuditable
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 320;
    private readonly List<ExternalIdentity> _externalIdentities = [];

    private User()
    {
    }

    /// <summary>Sempre normalizado (minúsculas, sem espaços) e único em toda a base.</summary>
    public string Email { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public DateTimeOffset? EmailVerifiedAt { get; private set; }

    public bool IsActive { get; private set; } = true;

    [NotAudited]
    public DateTimeOffset? LastLoginAt { get; private set; }

    /// <summary>Empresa em que a pessoa estava por último: é onde o próximo login entra.</summary>
    public Guid? LastTenantId { get; private set; }

    public IReadOnlyCollection<ExternalIdentity> ExternalIdentities => _externalIdentities;

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public bool IsEmailVerified => EmailVerifiedAt is not null;

    /// <summary>
    /// Conta criada no primeiro login por um provedor externo, já vinculada a ele. O e-mail só nasce
    /// confirmado quando o provedor garante que a pessoa é dona dele (ou quando um convite comprova).
    /// </summary>
    public static User CreateFromExternal(
        ExternalIdentityInfo identity,
        string email,
        bool emailVerified,
        DateTimeOffset now)
    {
        var user = new User
        {
            Email = NormalizeEmail(email),
            Name = NameOrEmail(identity.Name, email),
            EmailVerifiedAt = emailVerified ? now : null,
        };
        user._externalIdentities.Add(ExternalIdentity.Create(user.Id, identity, now));
        return user;
    }

    public static string NormalizeEmail(string email) => EmailAddresses.Normalize(email);

    public void RegisterSuccessfulLogin(DateTimeOffset now) => LastLoginAt = now;

    /// <summary>
    /// Pede para conferir o acesso desta pessoa ao app no provedor de identidade (a página inicial do ecossistema
    /// mostra o app por ele). Vale depois de login e de entrar ou sair de uma empresa.
    /// </summary>
    public void RequestAccessReview() => Raise(new AccessReviewRequested(Id));

    public void RememberTenant(Guid tenantId) => LastTenantId = tenantId;

    public void VerifyEmail(DateTimeOffset now) => EmailVerifiedAt ??= now;

    public ExternalIdentity? FindExternalIdentity(string provider, string subject) =>
        _externalIdentities.FirstOrDefault(identity => identity.Matches(provider, subject));

    /// <summary>Uma conta por provedor (o provedor de identidade).</summary>
    public Result LinkExternalIdentity(ExternalIdentityInfo identity, DateTimeOffset now)
    {
        if (FindExternalIdentity(identity.Provider, identity.Subject) is not null)
        {
            return Result.Success();
        }

        if (_externalIdentities.Any(existing => existing.Provider == identity.Provider))
        {
            return AuthErrors.ProviderAlreadyLinked;
        }

        _externalIdentities.Add(ExternalIdentity.Create(Id, identity, now));
        return Result.Success();
    }

    /// <summary>O nome vem do provedor e pode faltar ou passar do limite da coluna.</summary>
    private static string NameOrEmail(string? name, string email)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return NormalizeEmail(email);
        }

        return trimmed.Length > MaxNameLength ? trimmed[..MaxNameLength] : trimmed;
    }
}
