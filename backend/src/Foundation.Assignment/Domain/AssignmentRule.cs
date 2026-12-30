using Foundation.Domain;

namespace Foundation.Assignment;

/// <summary>
/// Quem recebe o que chega por uma porta de entrada do app (<see cref="EntryPoint"/>, como
/// <c>quote.request</c>), na empresa toda ou só num recorte dela (<see cref="Scope"/>, como o id de um
/// canal). Sem regra, o que chega fica sem responsável, na fila de quem pode pegar.
/// </summary>
public sealed class AssignmentRule : Entity, ITenantOwned, IAuditable
{
    public const int MaxEntryPointLength = 60;

    public const int MaxScopeLength = 100;

    private AssignmentRule()
    {
    }

    public Guid TenantId { get; private set; }

    public string EntryPoint { get; private set; } = null!;

    /// <summary>O recorte da porta (o canal, o funil); nulo vale para a porta toda.</summary>
    public string? Scope { get; private set; }

    /// <summary>A pessoa que recebe (o <c>User.Id</c> do app).</summary>
    public Guid AssigneeId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    internal static AssignmentRule Create(string entryPoint, string? scope, Guid assigneeId) => new()
    {
        EntryPoint = entryPoint,
        Scope = scope,
        AssigneeId = assigneeId,
    };

    internal void ChangeAssignee(Guid assigneeId) => AssigneeId = assigneeId;
}
