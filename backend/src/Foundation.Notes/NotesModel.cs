using Microsoft.EntityFrameworkCore;
using Foundation.Files;
using Foundation.Identity;

namespace Foundation.Notes;

public static class NotesModelBuilderExtensions
{
    /// <summary>
    /// As tabelas das notas (<c>notes</c> e <c>note_attachments</c>) no modelo do app, com chave para a
    /// empresa <typeparamref name="TTenant"/>, para quem escreveu e para os arquivos. Chame depois de
    /// <c>AddFoundationFiles</c>. A migration é gerada no app; o filtro de empresa vem do <c>PlatformDbContext</c>.
    /// </summary>
    public static ModelBuilder AddFoundationNotes<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<Note>(builder =>
        {
            builder.ToTable("notes");
            builder.Property(note => note.Target).HasMaxLength(Note.MaxTargetLength);
            builder.Property(note => note.Body).HasMaxLength(Note.MaxBodyLength);
            builder.PrimitiveCollection(note => note.MentionedUserIds).HasColumnType("uuid[]");

            // A lista de um alvo: fixadas primeiro, depois da mais nova para a mais antiga.
            builder.HasIndex(note => new { note.TenantId, note.Target, note.Pinned, note.CreatedAt }).IsDescending(false, false, true, true);

            // As notas que marcam uma pessoa (ler as menções dela ao abrir o alvo).
            builder.HasIndex(note => note.MentionedUserIds).HasMethod("gin");

            builder.HasOne<TTenant>().WithMany().HasForeignKey(note => note.TenantId).OnDelete(DeleteBehavior.Cascade);

            // Quem escreveu pode ter a conta apagada: a nota fica, sem autor.
            builder.HasOne<User>().WithMany().HasForeignKey(note => note.AuthorId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<NoteAttachment>(builder =>
        {
            builder.ToTable("note_attachments");

            // Um arquivo é de uma nota só.
            builder.HasIndex(attachment => attachment.FileId).IsUnique();
            builder.HasIndex(attachment => new { attachment.NoteId, attachment.Position });

            builder.HasOne<TTenant>().WithMany().HasForeignKey(attachment => attachment.TenantId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<Note>().WithMany().HasForeignKey(attachment => attachment.NoteId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<StoredFile>().WithMany().HasForeignKey(attachment => attachment.FileId).OnDelete(DeleteBehavior.Cascade);
        });

        return modelBuilder;
    }
}

/// <summary>Os anexos das notas usam os arquivos deles: a limpeza não os apaga.</summary>
internal sealed class NoteFileUsage(INotesDbContext db) : IStoredFileUsage
{
    public IQueryable<Guid> UsedFileIds() =>
        db.NoteAttachments.IgnoreQueryFilters([Application.QueryFilters.Tenant]).Select(attachment => attachment.FileId);
}
