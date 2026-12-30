using Microsoft.EntityFrameworkCore;
using Foundation.Domain;
using Foundation.Identity;

namespace Foundation.Assignment;

/// <summary>
/// O que o responsável padrão lê e grava no banco do app. O contexto do app implementa (a tabela entra no
/// modelo com <see cref="AssignmentModelBuilderExtensions.AddFoundationAssignment"/>); as regras são da
/// empresa e vêm filtradas. Os vínculos e as contas vêm da identidade, para conferir quem pode receber.
/// </summary>
public interface IAssignmentDbContext : IIdentityDbContext
{
    DbSet<AssignmentRule> AssignmentRules { get; }
}

/// <summary>Uma porta por onde chegam registros no app sem ninguém escolher o responsável.</summary>
/// <param name="Id">Curto, gravado nas regras (não renomear): <c>quote.request</c>, <c>conversation.new</c>.</param>
/// <param name="Name">Como a tela chama: "Pedidos de orçamento".</param>
/// <param name="Description">Uma frase do que chega por ela, para a tela de configuração.</param>
/// <param name="EligiblePermission">
/// Quem pode receber (e pegar): os membros cujo papel tem esta permissão no app.
/// </param>
/// <param name="ScopeName">
/// Quando a porta tem recortes (um responsável por canal, por funil), como a tela os chama ("Canal").
/// Nulo: só a regra da porta toda. Os recortes vêm de um <see cref="IAssignmentScopeSource"/>.
/// </param>
public sealed record AssignmentEntryPoint(
    string Id,
    string Name,
    string Description,
    string EligiblePermission,
    string? ScopeName = null);

/// <summary>Um recorte de uma porta de entrada: o id gravado na regra e o nome na tela.</summary>
public sealed record AssignmentScopeOption(string Id, string Name);

/// <summary>
/// Os recortes de uma porta de entrada (os canais, os funis da empresa). Um por porta que tem
/// <see cref="AssignmentEntryPoint.ScopeName"/>; lê na empresa da requisição.
/// </summary>
public interface IAssignmentScopeSource
{
    string EntryPoint { get; }

    Task<IReadOnlyList<AssignmentScopeOption>> ListAsync(CancellationToken cancellationToken);
}

public sealed class AssignmentOptions
{
    /// <summary>As portas de entrada do app, na ordem em que a tela mostra.</summary>
    public IList<AssignmentEntryPoint> EntryPoints { get; } = [];

    /// <summary>Ver as regras. Nulo: quem está logado na empresa.</summary>
    public string? ReadPermission { get; set; }

    /// <summary>Mudar as regras. Obrigatória: é de quem configura a empresa.</summary>
    public string ManagePermission { get; set; } = null!;

    internal AssignmentEntryPoint? Find(string entryPoint) =>
        EntryPoints.FirstOrDefault(candidate => candidate.Id == entryPoint);
}

public static class AssignmentErrors
{
    public static readonly Error UnknownEntryPoint = Error.NotFound("assignment.unknown_entry_point", "Esta porta de entrada não existe no app.");

    public static readonly Error UnknownScope = Field("scope", "Este recorte não existe mais. Recarregue e escolha de novo.");

    public static readonly Error NoScopes = Field("scope", "Esta porta de entrada não tem recortes.");

    public static readonly Error NotEligible = Field("assigneeId", "Esta pessoa não está na equipe ou não pode receber o que chega por aqui.");

    internal static Error Field(string field, string message) =>
        Error.Validation(new Dictionary<string, string[]> { [field] = [message] });
}
