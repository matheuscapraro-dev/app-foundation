using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Labels;

/// <summary>
/// O que as etiquetas leem e gravam no banco do app. O contexto do app implementa (as tabelas entram no
/// modelo com <see cref="LabelsModelBuilderExtensions.AddFoundationLabels"/>); tudo é da empresa e vem filtrado.
/// </summary>
public interface ILabelsDbContext
{
    DbSet<LabelGroup> LabelGroups { get; }

    DbSet<Label> Labels { get; }

    DbSet<LabelAssignment> LabelAssignments { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Onde o app guarda marcações de etiqueta fora de <see cref="LabelAssignment"/> (uma tabela própria, como
/// a das etiquetas de um pedido). Cada linha devolvida é um uso, para o catálogo contar em quantos
/// registros cada etiqueta está. Pode haver vários; nenhum é obrigatório.
/// </summary>
public interface ILabelUsage
{
    IQueryable<Guid> UsedLabelIds();
}

/// <summary>Um lugar do app onde etiquetas valem: o id (gravado nos grupos, não renomear) e o nome na tela.</summary>
/// <param name="Id">Curto, em minúsculas: <c>task</c>, <c>project</c>.</param>
/// <param name="Name">Como a tela chama: "Tarefas", "Projetos".</param>
public sealed record LabelScope(string Id, string Name);

public sealed class LabelsOptions
{
    /// <summary>Os escopos do app, na ordem em que a tela mostra. Grupo só vale em escopo daqui.</summary>
    public IList<LabelScope> Scopes { get; } = [];

    /// <summary>Quantas etiquetas um registro tem no máximo.</summary>
    public int MaxPerItem { get; set; } = 20;

    /// <summary>Ver o catálogo (e receber a mudança nas telas). Nulo: quem está logado na empresa.</summary>
    public string? ReadPermission { get; set; }

    /// <summary>Criar etiqueta solta, na hora de etiquetar. Nulo: quem está logado na empresa.</summary>
    public string? WritePermission { get; set; }

    /// <summary>Grupos, renomear, recolorir e tirar etiquetas. Obrigatória: é de quem configura a empresa.</summary>
    public string ManagePermission { get; set; } = null!;

    internal bool HasScope(string scope) => Scopes.Any(candidate => candidate.Id == scope);
}

/// <summary>As etiquetas de um registro mudaram: os nomes que entraram e os que saíram (para o histórico do app).</summary>
public sealed record LabelChange(IReadOnlyList<string> Added, IReadOnlyList<string> Removed)
{
    public bool IsEmpty => Added.Count == 0 && Removed.Count == 0;
}

public static class LabelErrors
{
    public static readonly Error NotFound = Error.NotFound("labels.not_found", "Etiqueta não encontrada.");

    public static readonly Error GroupNotFound = Error.NotFound("labels.group_not_found", "Grupo de etiquetas não encontrado.");

    public static readonly Error NameTaken = Field("name", "Já existe uma etiqueta com este nome aqui.");

    public static readonly Error UnknownLabel = Field("labelIds", "Alguma das etiquetas não existe mais. Recarregue e escolha de novo.");

    public static Error OutOfScope(string groupName) => Field("labelIds", $"As etiquetas de {groupName} não valem aqui.");

    public static Error SingleChoice(string groupName) => Field("labelIds", $"Escolha só uma etiqueta de {groupName}.");

    public static Error TooMany(int max) => Field("labelIds", $"Cada registro tem no máximo {max} etiquetas.");

    public static Error Required(string groupName) => Error.Conflict(
        "labels.required",
        $"Escolha {groupName.ToLowerInvariant()} antes de seguir.");

    internal static Error Field(string field, string message) =>
        Error.Validation(new Dictionary<string, string[]> { [field] = [message] });
}
