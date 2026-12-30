using Foundation.Labels;

namespace TemplateApp.Application.Organize;

/// <summary>
/// As listas do app que se organizam: onde as etiquetas valem (os escopos dos grupos) e que listas têm
/// visões salvas. O app novo não tem lista: módulo novo soma aqui o escopo e a lista dele (receita em
/// docs/arquitetura.md, "Etiquetas e visões"). Os ids são gravados no banco: não renomeie.
/// </summary>
public static class AppLists
{
    /// <summary>Ex.: <c>new("task", "Tarefas")</c>. Sem escopo, só as etiquetas soltas existem.</summary>
    public static IReadOnlyList<LabelScope> LabelScopes { get; } = [];

    /// <summary>Ex.: <c>"tasks"</c>, a lista de tarefas, igual ao <c>board</c> do front.</summary>
    public static IReadOnlyList<string> ViewBoards { get; } = [];
}
