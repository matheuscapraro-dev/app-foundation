using Microsoft.EntityFrameworkCore;
using Foundation.Files;
using Foundation.Identity;
using Foundation.Notifications;

namespace Foundation.Notes;

/// <summary>
/// O que as notas leem e gravam no banco do app. O contexto do app implementa (as tabelas entram no
/// modelo com <see cref="NotesModelBuilderExtensions.AddFoundationNotes"/>, depois das de arquivos e de avisos).
/// </summary>
public interface INotesDbContext : IIdentityDbContext, IFilesDbContext, INotificationsDbContext
{
    DbSet<Note> Notes { get; }

    DbSet<NoteAttachment> NoteAttachments { get; }

    new Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>O que quem está logado pode fazer nas notas de um alvo.</summary>
public enum NoteAccess
{
    /// <summary>O alvo não existe ou a pessoa não o vê: a resposta é "não encontrado".</summary>
    None = 0,

    /// <summary>Lê, fixa e baixa os arquivos; não escreve.</summary>
    Read = 1,

    /// <summary>Lê e escreve (corrigir e apagar continuam só de quem escreveu).</summary>
    Write = 2,
}

/// <summary>Como um alvo aparece num aviso: o nome e para onde o link leva.</summary>
/// <param name="Title">O nome do registro ("a tarefa Trocar o piso", "o cliente Acme").</param>
/// <param name="Path">O caminho do registro no front do app (<c>/tasks/123</c>); a nota vai como <c>?note=&lt;id&gt;</c>.</param>
public sealed record NoteTargetInfo(string Title, string Path);

/// <summary>
/// O app diz quem pode o quê nas notas de cada alvo e como cada alvo aparece. A plataforma pergunta antes
/// de ler ou escrever e ao montar o aviso de menção; o alvo é sempre o que o próprio app escreveu.
/// </summary>
public interface INoteTargets
{
    /// <summary>O que quem está logado pode fazer nas notas do alvo.</summary>
    Task<NoteAccess> AccessAsync(string target, CancellationToken cancellationToken);

    /// <summary>
    /// O nome e o caminho de vários alvos de uma vez (para os avisos). O alvo que sumiu fica de fora, e o
    /// aviso dele some da lista.
    /// </summary>
    Task<IReadOnlyDictionary<string, NoteTargetInfo>> DescribeAsync(IReadOnlyCollection<string> targets, CancellationToken cancellationToken);
}

/// <summary>Os nomes das notas que o app vê de fora: o tipo de aviso da menção e o uso dos arquivos.</summary>
public static class NoteNames
{
    /// <summary>O tipo de aviso da menção (tópico <c>mention</c>). Gravado: não renomear.</summary>
    public const string MentionKind = "note.mention";

    /// <summary>O tópico da menção, na central e nas preferências.</summary>
    public const string MentionTopic = "mention";

    /// <summary>O uso dos arquivos anexados às notas. Gravado: não renomear.</summary>
    public const string AttachmentPurpose = "note.attachment";
}

/// <summary>As regras do que pode ir anexado numa nota: documentos, imagens e ZIP, até 50 MB cada.</summary>
public static class NotePolicies
{
    public static readonly FilePolicy Attachment = new(
        NoteNames.AttachmentPurpose,
        MaxBytes: 50L * 1024 * 1024,
        [.. FileTypes.Documents, .. FileTypes.Images, FileTypes.Zip]);
}

public sealed class NotesOptions
{
    /// <summary>
    /// O identificador do app nos alvos (<c>tasks</c>), para a referência de cada nota nos avisos:
    /// <c>&lt;app&gt;/note/&lt;id&gt;</c>.
    /// </summary>
    public string App { get; set; } = null!;

    /// <summary>A referência de uma nota, alvo do aviso de menção.</summary>
    public string NoteTarget(Guid noteId) => $"{App}/note/{noteId:D}";

    /// <summary>O id da nota numa referência de nota deste app; nulo para qualquer outra coisa.</summary>
    public Guid? NoteIdOf(string target) =>
        target.StartsWith($"{App}/note/", StringComparison.Ordinal) && Guid.TryParse(target.AsSpan(App.Length + 6), out var id) ? id : null;
}
