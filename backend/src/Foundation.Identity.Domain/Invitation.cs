using Foundation.Domain;


namespace Foundation.Identity;

/// <summary>Situação de um convite. Persistida como texto; não renomear os membros.</summary>
public enum InvitationStatus
{
    Pending = 1,
    Accepted = 2,
    Revoked = 3,
}

/// <summary>
/// Convite para alguém entrar na empresa com um papel. O token do link é gerado por quem envia o
/// e-mail (só o hash fica aqui); cada reenvio troca o token e invalida o link anterior.
/// </summary>
public sealed class Invitation : AggregateRoot, ITenantOwned, IAuditable
{
    public const int MaxHashLength = 64;

    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private Invitation()
    {
    }

    public Guid TenantId { get; private set; }

    public string Email { get; private set; } = null!;

    public Role Role { get; private set; }

    public Guid InvitedByUserId { get; private set; }

    public InvitationStatus Status { get; private set; }

    /// <summary>Identifica o envio atual; o evento de um envio antigo é ignorado.</summary>
    public Guid SendId { get; private set; }

    public string? TokenHash { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public Guid? AcceptedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public static Invitation Create(string email, Role role, Guid invitedByUserId, DateTimeOffset now)
    {
        var invitation = new Invitation
        {
            Email = User.NormalizeEmail(email),
            Role = role,
            InvitedByUserId = invitedByUserId,
            Status = InvitationStatus.Pending,
        };
        invitation.StartSending(now);
        return invitation;
    }

    public bool IsPending(DateTimeOffset now) => Status == InvitationStatus.Pending && ExpiresAt > now;

    /// <summary>Pode ser aceito por quem tem o link do último e-mail.</summary>
    public bool IsAcceptable(DateTimeOffset now) => IsPending(now) && TokenHash is not null;

    /// <summary>Manda de novo, com link novo e prazo renovado. Também revive um convite vencido.</summary>
    public Result Resend(DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending)
        {
            return MemberErrors.InvitationNotPending;
        }

        StartSending(now);
        return Result.Success();
    }

    /// <summary>Grava o hash do token do e-mail, se o envio ainda for o atual.</summary>
    public bool TryIssue(Guid sendId, string tokenHash)
    {
        if (sendId != SendId || SentAt is not null || Status != InvitationStatus.Pending)
        {
            return false;
        }

        TokenHash = tokenHash;
        return true;
    }

    public void MarkSent(DateTimeOffset now) => SentAt = now;

    public Result Accept(Guid userId, DateTimeOffset now)
    {
        if (!IsAcceptable(now))
        {
            return MemberErrors.InvitationInvalid;
        }

        Status = InvitationStatus.Accepted;
        AcceptedAt = now;
        AcceptedByUserId = userId;
        TokenHash = null;
        return Result.Success();
    }

    public Result Revoke()
    {
        if (Status != InvitationStatus.Pending)
        {
            return MemberErrors.InvitationNotPending;
        }

        Status = InvitationStatus.Revoked;
        TokenHash = null;
        return Result.Success();
    }

    private void StartSending(DateTimeOffset now)
    {
        SendId = Guid.CreateVersion7();
        TokenHash = null;
        SentAt = null;
        ExpiresAt = now + Lifetime;
        Raise(new InvitationSent(Id, SendId));
    }
}
