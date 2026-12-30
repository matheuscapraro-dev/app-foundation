using Foundation.Domain;


namespace Foundation.Identity;

/// <summary>
/// O que o provedor de identidade (o provedor de identidade, por OIDC) provou sobre a pessoa, já validado
/// (assinatura, emissor, audiência). <see cref="Subject"/> é o identificador estável dela no
/// provedor; o e-mail é só informativo e pode mudar.
/// </summary>
/// <param name="EmailVerified">
/// O provedor garante que a pessoa é dona do e-mail. Só com isso uma conta existente com o mesmo
/// e-mail é vinculada sozinha.
/// </param>
public sealed record ExternalIdentityInfo(
    string Provider,
    string Subject,
    string? Email,
    bool EmailVerified,
    string? Name)
{
    /// <summary>
    /// A organização do provedor a que a pessoa pertence; no provedor de identidade, a organização é a empresa,
    /// com o mesmo id em todos os apps. Nula quando o provedor não diz.
    /// </summary>
    public string? OrganizationId { get; init; }
}

/// <summary>Vínculo da conta com um provedor externo. Filho de <see cref="User"/>.</summary>
public sealed class ExternalIdentity : Entity
{
    public const int MaxProviderLength = 50;
    public const int MaxSubjectLength = 255;

    private ExternalIdentity()
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>Chave do provedor na configuração (<c>foundation</c>).</summary>
    public string Provider { get; private set; } = null!;

    /// <summary>
    /// Identificador da pessoa no provedor (o <c>sub</c>).
    /// Único por provedor.
    /// </summary>
    public string Subject { get; private set; } = null!;

    /// <summary>E-mail informado pelo provedor no momento do vínculo, para a pessoa reconhecer a conta.</summary>
    public string? Email { get; private set; }

    public DateTimeOffset LinkedAt { get; private set; }

    [NotAudited]
    public DateTimeOffset? LastUsedAt { get; private set; }

    internal static ExternalIdentity Create(Guid userId, ExternalIdentityInfo identity, DateTimeOffset now) => new()
    {
        UserId = userId,
        Provider = identity.Provider,
        Subject = identity.Subject,
        Email = identity.Email is { Length: > 0 } email ? User.NormalizeEmail(email) : null,
        LinkedAt = now,
    };

    public bool Matches(string provider, string subject) =>
        string.Equals(Provider, provider, StringComparison.Ordinal) && string.Equals(Subject, subject, StringComparison.Ordinal);

    public void MarkUsed(DateTimeOffset now) => LastUsedAt = now;
}
