using Foundation.Domain;


namespace Foundation.Identity;

/// <summary>
/// A participação de uma conta numa empresa, com o papel dela lá. Apagar o vínculo tira o acesso:
/// as sessões daquela empresa deixam de valer na próxima validação.
/// </summary>
public sealed class Membership : Entity, ITenantOwned, IAuditable
{
    private Membership()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public Role Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    /// <summary>
    /// A empresa é informada aqui porque o vínculo nasce no cadastro ou ao aceitar convite, quando o
    /// escopo da requisição ainda não tem empresa (ou tem outra).
    /// </summary>
    public static Membership Create(Guid tenantId, Guid userId, Role role) => new()
    {
        TenantId = tenantId,
        UserId = userId,
        Role = role,
    };

    /// <summary>
    /// Quem pode mexer em quem: o dono, em todos; o administrador, em todos menos donos, e não pode
    /// promover ninguém a dono.
    /// </summary>
    public static bool CanManage(Role actor, Role target) => actor switch
    {
        Role.Owner => true,
        Role.Admin => target != Role.Owner,
        _ => false,
    };

    /// <param name="ownerCount">Quantos donos a empresa tem hoje, para nunca ficar sem nenhum.</param>
    public Result ChangeRole(Role newRole, Role actorRole, int ownerCount)
    {
        if (!CanManage(actorRole, Role) || !CanManage(actorRole, newRole))
        {
            return MemberErrors.CannotManageRole;
        }

        if (Role == Role.Owner && newRole != Role.Owner && ownerCount <= 1)
        {
            return MemberErrors.LastOwner;
        }

        Role = newRole;
        return Result.Success();
    }

    /// <summary>
    /// O papel que outro app da mesma empresa deu à pessoa (a equipe é da empresa, ADR 0008). A regra de
    /// quem pode mexer em quem já valeu no app de origem; aqui vale só a de nunca ficar sem dono.
    /// </summary>
    /// <param name="ownerCount">Quantos donos a empresa tem hoje neste app.</param>
    public Result ApplySharedRole(Role newRole, int ownerCount)
    {
        if (LeavesWithoutOwner(newRole, ownerCount))
        {
            return MemberErrors.LastOwner;
        }

        Role = newRole;
        return Result.Success();
    }

    /// <summary>A pessoa saiu da empresa em outro app: sai daqui também, se a empresa não ficar sem dono.</summary>
    /// <param name="ownerCount">Quantos donos a empresa tem hoje neste app.</param>
    public Result CanLeaveBySharedChange(int ownerCount) =>
        LeavesWithoutOwner(newRole: null, ownerCount) ? MemberErrors.LastOwner : Result.Success();

    public Result CanBeRemovedBy(Guid actorUserId, Role actorRole, int ownerCount)
    {
        if (UserId == actorUserId)
        {
            return MemberErrors.CannotRemoveSelf;
        }

        if (!CanManage(actorRole, Role))
        {
            return MemberErrors.CannotManageRole;
        }

        return Role == Role.Owner && ownerCount <= 1 ? MemberErrors.LastOwner : Result.Success();
    }

    private bool LeavesWithoutOwner(Role? newRole, int ownerCount) =>
        Role == Role.Owner && newRole != Role.Owner && ownerCount <= 1;
}
