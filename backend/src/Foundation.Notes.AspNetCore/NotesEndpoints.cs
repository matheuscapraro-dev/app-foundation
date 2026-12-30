using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Foundation.Files;
using Foundation.Web;

namespace Foundation.Notes.AspNetCore;

/// <summary>Ler as menções de quem vê nas notas de um alvo (a tela do alvo aberta).</summary>
public sealed record MarkNotesRead(string Target);

/// <summary>As rotas das notas de um alvo, para quem está logado numa empresa.</summary>
public static class NotesEndpoints
{
    /// <summary>
    /// <c>{pattern}</c> (padrão <c>/notes</c>, dentro do grupo da API): lista de um alvo, escrever, corrigir,
    /// apagar, restaurar, fixar, ler as menções, quem pode ser marcado, enviar arquivo e baixar. Quem pode ler e escrever
    /// em cada alvo é o app que diz (<see cref="INoteTargets"/>); o app põe a permissão de uso dele no grupo devolvido.
    /// </summary>
    public static RouteGroupBuilder MapFoundationNotes(this IEndpointRouteBuilder routes, string pattern = "/notes")
    {
        ArgumentNullException.ThrowIfNull(routes);
        var group = routes.MapGroup(pattern).WithTags("Notes").RequireAuthorization();

        group.MapGet("/", async (string target, NoteBook book, CancellationToken cancellationToken) =>
                (await book.ListAsync(target, cancellationToken)).ToOk())
            .WithName("ListNotes")
            .WithSummary("As notas de um alvo: fixadas primeiro, depois da mais nova para a mais antiga.");

        group.MapPost("/", async (WriteNote body, NoteEditor editor, CancellationToken cancellationToken) =>
                (await editor.WriteAsync(body, cancellationToken)).ToOk())
            .WithName("WriteNote")
            .WithSummary("Escreve uma nota no alvo, com menções e os arquivos já enviados.");

        group.MapPut("/{id:guid}", async (Guid id, EditNote body, NoteEditor editor, CancellationToken cancellationToken) =>
                (await editor.EditAsync(id, body, cancellationToken)).ToOk())
            .WithName("EditNote")
            .WithSummary("Corrige o texto e os arquivos de uma nota (só quem escreveu).");

        group.MapDelete("/{id:guid}", async (Guid id, NoteEditor editor, CancellationToken cancellationToken) =>
                (await editor.DeleteAsync(id, cancellationToken)).ToNoContent())
            .WithName("DeleteNote")
            .WithSummary("Exclui uma nota, com os arquivos dela (só quem escreveu); dá para restaurar.");

        group.MapPost("/{id:guid}/restore", async (Guid id, NoteEditor editor, CancellationToken cancellationToken) =>
                (await editor.RestoreAsync(id, cancellationToken)).ToNoContent())
            .WithName("RestoreNote")
            .WithSummary("Traz de volta uma nota excluída, com os arquivos (quem pode escrever no alvo).");

        group.MapPut("/{id:guid}/pin", async (Guid id, PinNote body, NoteEditor editor, CancellationToken cancellationToken) =>
                (await editor.PinAsync(id, body.Pinned, cancellationToken)).ToOk())
            .WithName("PinNote")
            .WithSummary("Fixa a nota no topo do alvo, ou solta.");

        group.MapPost("/read", async (MarkNotesRead body, NoteEditor editor, CancellationToken cancellationToken) =>
                (await editor.MarkReadAsync(body.Target, cancellationToken)).ToNoContent())
            .WithName("MarkNoteMentionsRead")
            .WithSummary("Quem vê abriu as notas do alvo: as menções dele ali ficam lidas.");

        group.MapGet("/mentionable", (NoteBook book, CancellationToken cancellationToken) => book.MentionableAsync(cancellationToken))
            .WithName("ListMentionablePeople")
            .WithSummary("Quem pode ser marcado: os membros ativos da empresa.");

        group.MapGet("/uploads/policy", () => FileUploads.Describe(NotePolicies.Attachment))
            .WithName("GetNoteUploadPolicy")
            .WithSummary("Os tipos e o tamanho aceitos nos arquivos das notas, para a tela recusar antes de enviar.");

        group.MapPost("/uploads", async (StartNoteUpload body, NoteEditor editor, CancellationToken cancellationToken) =>
                (await editor.StartUploadAsync(body, cancellationToken)).ToOk())
            .WithName("StartNoteUpload")
            .WithSummary("Reserva o envio de um arquivo para uma nota e devolve o link do storage.");

        group.MapGet("/{id:guid}/files/{fileId:guid}", async (Guid id, Guid fileId, bool? inline, NoteEditor editor, CancellationToken cancellationToken) =>
            {
                var link = await editor.DownloadAsync(id, fileId, inline ?? false, cancellationToken);
                return link.IsSuccess ? Results.Redirect(link.Value.ToString()) : link.ToOk();
            })
            .WithName("DownloadNoteFile")
            .WithSummary("Leva ao arquivo de uma nota: mostra (imagem, PDF) ou baixa com o nome original.");

        return group;
    }
}
