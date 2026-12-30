using TemplateApp.Application.Notifications;
using Foundation.Notes;

namespace TemplateApp.Application.Notes;

/// <summary>
/// Em que registros do app existem notas (as da plataforma: texto com menções, arquivos, fixar), quem lê
/// e escreve em cada um e como cada um aparece no aviso de menção. O alvo é a referência do app
/// (<see cref="AppTargets"/>). O app novo não tem registro com notas: tipo novo entra nos dois
/// <c>switch</c> (receita em docs/arquitetura.md, "Notas").
/// </summary>
internal sealed class AppNoteTargets : INoteTargets
{
    public Task<NoteAccess> AccessAsync(string target, CancellationToken cancellationToken)
    {
        if (!AppTargets.TryParse(target, out var type, out _))
        {
            return Task.FromResult(NoteAccess.None);
        }

        return type switch
        {
            // "task" => TaskAccessAsync(id, cancellationToken): None se não existe (ou a pessoa não vê),
            // Read se só lê, Write se escreve.
            _ => Task.FromResult(NoteAccess.None),
        };
    }

    public Task<IReadOnlyDictionary<string, NoteTargetInfo>> DescribeAsync(
        IReadOnlyCollection<string> targets,
        CancellationToken cancellationToken)
    {
        // Para cada tipo: buscar os registros de uma vez e devolver o nome ("a tarefa Trocar o piso") e o
        // caminho no front ("/tasks/123"). O alvo que sumiu fica de fora, e o aviso dele some da lista.
        IReadOnlyDictionary<string, NoteTargetInfo> described = new Dictionary<string, NoteTargetInfo>();
        return Task.FromResult(described);
    }
}
