using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Domain;
using Foundation.Identity;

namespace Foundation.Assignment;

/// <summary>Uma pessoa que recebe (ou pode receber), com o nome para a tela.</summary>
public sealed record AssignmentPersonResponse(Guid Id, string Name);

/// <summary>O responsável de um recorte da porta (o canal, o funil); nulo cai na regra da porta toda.</summary>
public sealed record AssignmentScopeRuleResponse(string Id, string Name, AssignmentPersonResponse? Assignee);

/// <summary>Uma porta de entrada com as regras dela e quem pode ser escolhido.</summary>
/// <param name="Default">Quem recebe na porta toda; nulo: fica sem responsável, na fila.</param>
/// <param name="Scopes">Os recortes da porta, com o responsável de cada um; vazio quando a porta não tem recortes.</param>
/// <param name="Candidates">Os membros que podem receber, pelo nome.</param>
public sealed record AssignmentEntryPointResponse(
    string Id,
    string Name,
    string Description,
    string? ScopeName,
    AssignmentPersonResponse? Default,
    IReadOnlyList<AssignmentScopeRuleResponse> Scopes,
    IReadOnlyList<AssignmentPersonResponse> Candidates);

public sealed record AssignmentRulesResponse(IReadOnlyList<AssignmentEntryPointResponse> EntryPoints);

/// <summary>Quem recebe numa porta (ou num recorte dela). Pessoa nula tira a regra: volta para a fila.</summary>
public sealed record AssignmentRuleInput(string? Scope, Guid? AssigneeId);

/// <summary>As regras de quem recebe, para a tela de configuração da empresa.</summary>
public sealed class AssignmentRules(
    IAssignmentDbContext db,
    AssignmentRouter router,
    IEnumerable<IAssignmentScopeSource> scopeSources,
    IOptions<AssignmentOptions> options)
{
    public async Task<AssignmentRulesResponse> GetAsync(CancellationToken cancellationToken)
    {
        var rules = await db.AssignmentRules.AsNoTracking().ToListAsync(cancellationToken);
        var names = await NamesAsync(rules.Select(rule => rule.AssigneeId), cancellationToken);
        var entryPoints = new List<AssignmentEntryPointResponse>();
        foreach (var entryPoint in options.Value.EntryPoints)
        {
            entryPoints.Add(await DescribeAsync(entryPoint, rules, names, cancellationToken));
        }

        return new AssignmentRulesResponse(entryPoints);
    }

    /// <summary>Põe, troca ou tira (pessoa nula) quem recebe na porta ou num recorte dela.</summary>
    public async Task<Result<AssignmentEntryPointResponse>> SetAsync(string entryPointId, AssignmentRuleInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (options.Value.Find(entryPointId) is not { } entryPoint)
        {
            return AssignmentErrors.UnknownEntryPoint;
        }

        var scope = string.IsNullOrWhiteSpace(input.Scope) ? null : input.Scope.Trim();
        if (scope is not null)
        {
            if (entryPoint.ScopeName is null)
            {
                return AssignmentErrors.NoScopes;
            }

            var scopes = await ScopesAsync(entryPoint.Id, cancellationToken);
            if (scopes.All(option => option.Id != scope))
            {
                return AssignmentErrors.UnknownScope;
            }
        }

        if (input.AssigneeId is { } assignee && !await router.IsEligibleAsync(entryPoint.Id, assignee, cancellationToken))
        {
            return AssignmentErrors.NotEligible;
        }

        var rule = await db.AssignmentRules.FirstOrDefaultAsync(
            candidate => candidate.EntryPoint == entryPoint.Id && candidate.Scope == scope,
            cancellationToken);
        switch (rule, input.AssigneeId)
        {
            case (null, { } assigneeId):
                db.AssignmentRules.Add(AssignmentRule.Create(entryPoint.Id, scope, assigneeId));
                break;
            case ({ } existing, { } assigneeId):
                existing.ChangeAssignee(assigneeId);
                break;
            case ({ } existing, null):
                db.AssignmentRules.Remove(existing);
                break;
        }

        await db.SaveChangesAsync(cancellationToken);

        var rules = await db.AssignmentRules.AsNoTracking().Where(candidate => candidate.EntryPoint == entryPoint.Id).ToListAsync(cancellationToken);
        var names = await NamesAsync(rules.Select(candidate => candidate.AssigneeId), cancellationToken);
        return await DescribeAsync(entryPoint, rules, names, cancellationToken);
    }

    private async Task<AssignmentEntryPointResponse> DescribeAsync(
        AssignmentEntryPoint entryPoint,
        IReadOnlyList<AssignmentRule> rules,
        IReadOnlyDictionary<Guid, string> names,
        CancellationToken cancellationToken)
    {
        AssignmentPersonResponse? Person(AssignmentRule? rule) =>
            rule is not null && names.TryGetValue(rule.AssigneeId, out var name) ? new AssignmentPersonResponse(rule.AssigneeId, name) : null;

        var ofEntryPoint = rules.Where(rule => rule.EntryPoint == entryPoint.Id).ToList();
        var scopes = entryPoint.ScopeName is null
            ? []
            : (await ScopesAsync(entryPoint.Id, cancellationToken))
                .Select(option => new AssignmentScopeRuleResponse(option.Id, option.Name, Person(ofEntryPoint.FirstOrDefault(rule => rule.Scope == option.Id))))
                .ToList();
        var candidates = await router.CandidatesAsync(entryPoint.Id, cancellationToken);

        return new AssignmentEntryPointResponse(
            entryPoint.Id,
            entryPoint.Name,
            entryPoint.Description,
            entryPoint.ScopeName,
            Person(ofEntryPoint.FirstOrDefault(rule => rule.Scope is null)),
            scopes,
            candidates);
    }

    private async Task<IReadOnlyList<AssignmentScopeOption>> ScopesAsync(string entryPoint, CancellationToken cancellationToken) =>
        scopeSources.FirstOrDefault(source => source.EntryPoint == entryPoint) is { } source
            ? await source.ListAsync(cancellationToken)
            : [];

    private async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await db.Users.AsNoTracking()
            .Where(user => wanted.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Name, cancellationToken);
    }
}
