using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Identity;

namespace Foundation.Assignment;

/// <summary>
/// Quem recebe o que chega: o app chama ao criar o registro por uma porta de entrada (o pedido de
/// orçamento que chegou, a conversa nova do canal) e grava a pessoa devolvida como responsável.
/// Também diz quem pode receber, para o app conferir o repassar e o pegar.
/// </summary>
public sealed class AssignmentRouter(
    IAssignmentDbContext db,
    IRolePermissions rolePermissions,
    IOptions<AssignmentOptions> options)
{
    /// <summary>
    /// A pessoa da regra do recorte; sem ela (ou se a pessoa não pode mais receber), a da porta toda;
    /// sem nenhuma, nulo: o registro fica sem responsável, na fila. Lê na empresa da requisição.
    /// </summary>
    /// <param name="entryPoint">Uma porta declarada em <see cref="AssignmentOptions.EntryPoints"/>.</param>
    /// <param name="scope">O recorte (o id do canal, do funil); nulo quando a porta não tem.</param>
    public async Task<Guid?> ResolveAsync(string entryPoint, string? scope, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPoint);
        if (options.Value.Find(entryPoint) is null)
        {
            throw new InvalidOperationException($"Assignment: a porta de entrada '{entryPoint}' não está em AssignmentOptions.EntryPoints.");
        }

        var rules = await db.AssignmentRules.AsNoTracking()
            .Where(rule => rule.EntryPoint == entryPoint && (rule.Scope == null || rule.Scope == scope))
            .ToListAsync(cancellationToken);

        // O recorte primeiro; a porta toda depois.
        foreach (var rule in rules.OrderBy(rule => rule.Scope is null))
        {
            if (await IsEligibleAsync(entryPoint, rule.AssigneeId, cancellationToken))
            {
                return rule.AssigneeId;
            }
        }

        return null;
    }

    /// <summary>
    /// A pessoa é membro da empresa, com a conta ativa, e o papel dela tem a permissão da porta: pode
    /// receber o que chega por ali (pela regra, por repasse ou pegando).
    /// </summary>
    public async Task<bool> IsEligibleAsync(string entryPoint, Guid userId, CancellationToken cancellationToken)
    {
        var roles = EligibleRoles(entryPoint);
        if (roles.Count == 0)
        {
            return false;
        }

        return await db.Memberships.AsNoTracking()
            .Where(membership => membership.UserId == userId && roles.Contains(membership.Role))
            .Join(db.Users.Where(user => user.IsActive), membership => membership.UserId, user => user.Id, (membership, _) => membership)
            .AnyAsync(cancellationToken);
    }

    /// <summary>Todos que podem receber pela porta, por nome.</summary>
    public async Task<IReadOnlyList<AssignmentPersonResponse>> CandidatesAsync(string entryPoint, CancellationToken cancellationToken)
    {
        var roles = EligibleRoles(entryPoint);
        if (roles.Count == 0)
        {
            return [];
        }

        var people = await db.Memberships.AsNoTracking()
            .Where(membership => roles.Contains(membership.Role))
            .Join(db.Users.Where(user => user.IsActive), membership => membership.UserId, user => user.Id, (_, user) => new { user.Id, user.Name })
            .ToListAsync(cancellationToken);

        return people
            .OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(person => new AssignmentPersonResponse(person.Id, person.Name))
            .ToList();
    }

    private List<Role> EligibleRoles(string entryPoint)
    {
        if (options.Value.Find(entryPoint) is not { } found)
        {
            return [];
        }

        return Enum.GetValues<Role>().Where(role => rolePermissions.For(role).Contains(found.EligiblePermission)).ToList();
    }
}
