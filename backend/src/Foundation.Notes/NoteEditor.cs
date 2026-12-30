using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Files;
using Foundation.Notifications;
using Foundation.Persistence;

namespace Foundation.Notes;

/// <summary>Escrever uma nota: o texto (com menções <c>&lt;@id&gt;</c>) e os arquivos já enviados, na ordem.</summary>
public sealed record WriteNote(string Target, string? Body, IReadOnlyList<Guid>? FileIds = null);

/// <summary>Corrigir: o texto e, se vierem, os arquivos (a lista inteira que a nota passa a ter; nulo mantém).</summary>
public sealed record EditNote(string? Body, IReadOnlyList<Guid>? FileIds = null);

public sealed record PinNote(bool Pinned);

/// <summary>Começar o envio de um arquivo para uma nota do alvo.</summary>
public sealed record StartNoteUpload(string Target, string FileName, string? ContentType, long Size);

/// <summary>
/// Escreve, corrige, apaga e fixa notas em nome de quem está logado, com as regras da plataforma e a
/// permissão do app em cada alvo (<see cref="INoteTargets"/>). Os arquivos sobem antes, direto ao storage
/// (<see cref="StartUploadAsync"/>), e são conferidos ao salvar a nota, tudo numa gravação só.
/// </summary>
public sealed class NoteEditor(
    INotesDbContext db,
    INoteTargets targets,
    FileUploads files,
    INotifier notifier,
    NoteBook book,
    ICurrentActor actor,
    IOptions<NotesOptions> options,
    TimeProvider timeProvider)
{
    public async Task<Result<NoteResponse>> WriteAsync(WriteNote request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var fileIds = request.FileIds ?? [];
        var body = request.Body ?? string.Empty;
        var valid = Validate(body, fileIds);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var allowed = await EnsureWriteAsync(request.Target, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var mentions = await EnsureTeamMembersAsync(Mentions.In(body).Where(userId => userId != actor.UserId).ToList(), cancellationToken);
        if (mentions.IsFailure)
        {
            return mentions.Error;
        }

        if (fileIds.Distinct().Count() != fileIds.Count || await AnyAlreadyUsedAsync(fileIds, cancellationToken))
        {
            return NoteErrors.FileAlreadyUsed;
        }

        // Todos conferidos antes de gravar: a nota não sai sem um arquivo que a pessoa viu na tela.
        var completed = await CompleteAllAsync(fileIds, cancellationToken);
        if (completed.IsFailure)
        {
            return completed.Error;
        }

        var note = Note.Create(request.Target, body, actor.UserId, withAttachments: fileIds.Count > 0);
        db.Notes.Add(note);
        Link(note.Id, fileIds, 0);
        await db.SaveChangesAsync(cancellationToken);
        return await book.GetAsync(note.Id, cancellationToken);
    }

    public async Task<Result<NoteResponse>> EditAsync(Guid noteId, EditNote request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body ?? string.Empty;
        var note = await FindReadableAsync(noteId, cancellationToken);
        if (note.IsFailure)
        {
            return note.Error;
        }

        var current = await db.NoteAttachments.Where(attachment => attachment.NoteId == noteId).OrderBy(attachment => attachment.Position).ToListAsync(cancellationToken);
        var currentIds = current.Select(attachment => attachment.FileId).ToList();
        var wanted = (request.FileIds ?? currentIds).ToList();
        var valid = Validate(body, wanted);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (!note.Value.IsAuthor(actor.UserId))
        {
            return NoteErrors.NotAuthor;
        }

        // Quem já estava marcado não é conferido de novo: a nota segue editável mesmo que alguém marcado
        // nela tenha saído da empresa.
        var mentions = await EnsureTeamMembersAsync(note.Value.NewMentionsIn(body), cancellationToken);
        if (mentions.IsFailure)
        {
            return mentions.Error;
        }

        var added = wanted.Except(currentIds).ToList();
        var removed = currentIds.Except(wanted).ToList();
        if (wanted.Distinct().Count() != wanted.Count || await AnyAlreadyUsedAsync(added, cancellationToken))
        {
            return NoteErrors.FileAlreadyUsed;
        }

        // Os arquivos novos primeiro: a recusa grava o arquivo recusado, e a nota ainda não mudou.
        var completed = await CompleteAllAsync(added, cancellationToken);
        if (completed.IsFailure)
        {
            return completed.Error;
        }

        var now = timeProvider.GetUtcNow();
        var edited = note.Value.Edit(body, actor.UserId, now, hasAttachments: wanted.Count > 0);
        if (edited.IsFailure)
        {
            return edited.Error;
        }

        if (added.Count > 0 || removed.Count > 0 || !currentIds.SequenceEqual(wanted))
        {
            await RemoveFilesAsync(current.Where(attachment => removed.Contains(attachment.FileId)).ToList(), cancellationToken);
            Link(noteId, added, 0);
            foreach (var attachment in current.Where(attachment => !removed.Contains(attachment.FileId)))
            {
                attachment.MoveTo(wanted.IndexOf(attachment.FileId));
            }

            foreach (var attachment in db.NoteAttachments.Local.Where(attachment => attachment.NoteId == noteId && added.Contains(attachment.FileId)))
            {
                attachment.MoveTo(wanted.IndexOf(attachment.FileId));
            }

            note.Value.Touch(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await book.GetAsync(noteId, cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid noteId, CancellationToken cancellationToken)
    {
        var note = await FindReadableAsync(noteId, cancellationToken);
        if (note.IsFailure)
        {
            return note.Error;
        }

        var deleted = note.Value.Delete(actor.UserId);
        if (deleted.IsFailure)
        {
            return deleted;
        }

        // Os arquivos ficam ligados à nota excluída: ela volta inteira se for restaurada.
        await notifier.RemoveForTargetAsync(options.Value.NoteTarget(noteId), cancellationToken);
        db.Notes.Remove(note.Value);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>Traz de volta uma nota excluída, com os arquivos: quem pode escrever no alvo.</summary>
    public async Task<Result> RestoreAsync(Guid noteId, CancellationToken cancellationToken)
    {
        var note = await db.Notes.IgnoreQueryFilters(QueryFilters.DeletedOnly)
            .FirstOrDefaultAsync(candidate => candidate.Id == noteId && candidate.DeletedAt != null, cancellationToken);
        if (note is null)
        {
            return NoteErrors.NotDeleted;
        }

        var allowed = await EnsureWriteAsync(note.Target, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        if (db is not DbContext context)
        {
            throw new InvalidOperationException("Notes: o INotesDbContext precisa ser um DbContext.");
        }

        context.Restore(note);
        note.Restored();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>Fixar no topo, ou soltar: qualquer pessoa que lê o alvo.</summary>
    public async Task<Result<NoteResponse>> PinAsync(Guid noteId, bool pinned, CancellationToken cancellationToken)
    {
        var note = await FindReadableAsync(noteId, cancellationToken);
        if (note.IsFailure)
        {
            return note.Error;
        }

        note.Value.SetPinned(pinned);
        await db.SaveChangesAsync(cancellationToken);
        return await book.GetAsync(noteId, cancellationToken);
    }

    /// <summary>Quem vê abriu as notas do alvo: os avisos de menção dele nessas notas ficam lidos.</summary>
    public async Task<Result> MarkReadAsync(string target, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } viewerId)
        {
            return NoteErrors.TargetNotFound;
        }

        if (await targets.AccessAsync(target, cancellationToken) == NoteAccess.None)
        {
            return NoteErrors.TargetNotFound;
        }

        var mentioning = await db.Notes
            .Where(note => note.Target == target && note.MentionedUserIds.Contains(viewerId))
            .Select(note => note.Id)
            .ToListAsync(cancellationToken);
        foreach (var noteId in mentioning)
        {
            await notifier.MarkTargetReadAsync(viewerId, options.Value.NoteTarget(noteId), cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>Reserva o envio de um arquivo para uma nota do alvo e devolve o link do storage.</summary>
    public async Task<Result<FileUploadResponse>> StartUploadAsync(StartNoteUpload request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = await EnsureWriteAsync(request.Target, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var reserved = await files.ReserveAsync(NotePolicies.Attachment, null, request.FileName, request.ContentType, request.Size, cancellationToken);
        if (reserved.IsFailure)
        {
            return reserved.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return reserved.Value;
    }

    /// <summary>O link para mostrar (imagem, PDF) ou baixar um arquivo de uma nota que quem pede lê.</summary>
    public async Task<Result<Uri>> DownloadAsync(Guid noteId, Guid fileId, bool inline, CancellationToken cancellationToken)
    {
        var note = await FindReadableAsync(noteId, cancellationToken);
        if (note.IsFailure)
        {
            return note.Error;
        }

        var file = await db.NoteAttachments
            .Where(attachment => attachment.NoteId == noteId && attachment.FileId == fileId)
            .Join(db.StoredFiles, attachment => attachment.FileId, stored => stored.Id, (_, stored) => stored)
            .FirstOrDefaultAsync(cancellationToken);
        return file is null ? FileErrors.NotFound : await files.DownloadUrlAsync(file, inline, cancellationToken);
    }

    private static Result Validate(string body, IReadOnlyList<Guid> fileIds)
    {
        if (string.IsNullOrWhiteSpace(body) && fileIds.Count == 0)
        {
            return NoteErrors.Empty;
        }

        if (body.Trim().Length > Note.MaxBodyLength)
        {
            return NoteErrors.TooLong;
        }

        if (Mentions.In(body).Count > Mentions.MaxPerNote)
        {
            return NoteErrors.TooManyMentions;
        }

        return fileIds.Count > Note.MaxAttachments ? NoteErrors.TooManyFiles : Result.Success();
    }

    private async Task<Result> EnsureWriteAsync(string target, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Length > Note.MaxTargetLength)
        {
            return NoteErrors.TargetNotFound;
        }

        return await targets.AccessAsync(target, cancellationToken) switch
        {
            NoteAccess.Write => Result.Success(),
            NoteAccess.Read => NoteErrors.CannotWrite,
            _ => NoteErrors.TargetNotFound,
        };
    }

    /// <summary>A nota, se quem pede lê o alvo dela; senão, "não encontrada" (não se diz que existe).</summary>
    private async Task<Result<Note>> FindReadableAsync(Guid noteId, CancellationToken cancellationToken)
    {
        var note = await db.Notes.FirstOrDefaultAsync(candidate => candidate.Id == noteId, cancellationToken);
        return note is null || await targets.AccessAsync(note.Target, cancellationToken) == NoteAccess.None
            ? NoteErrors.NotFound
            : note;
    }

    /// <summary>
    /// Só quem é membro ativo da empresa pode ser marcado: é quem consegue abrir o alvo pelo aviso. O filtro
    /// de empresa faz a conta; um id de outra empresa simplesmente não é achado.
    /// </summary>
    private async Task<Result> EnsureTeamMembersAsync(IReadOnlyList<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return Result.Success();
        }

        var members = await db.Memberships
            .Where(membership => userIds.Contains(membership.UserId))
            .Join(db.Users.Where(user => user.IsActive), membership => membership.UserId, user => user.Id, (membership, _) => membership.UserId)
            .CountAsync(cancellationToken);
        return members == userIds.Count ? Result.Success() : NoteErrors.MentionNotInTeam;
    }

    private Task<bool> AnyAlreadyUsedAsync(IReadOnlyList<Guid> fileIds, CancellationToken cancellationToken) =>
        fileIds.Count == 0
            ? Task.FromResult(false)
            : db.NoteAttachments.AnyAsync(attachment => fileIds.Contains(attachment.FileId), cancellationToken);

    private async Task<Result> CompleteAllAsync(IReadOnlyList<Guid> fileIds, CancellationToken cancellationToken)
    {
        foreach (var fileId in fileIds)
        {
            var completed = await files.CompleteAsync(NotePolicies.Attachment, fileId, cancellationToken);
            if (completed.IsFailure)
            {
                // A recusa já apagou os bytes; o registro recusado fica para a limpeza.
                await db.SaveChangesAsync(cancellationToken);
                return completed.Error;
            }
        }

        return Result.Success();
    }

    private void Link(Guid noteId, IReadOnlyList<Guid> fileIds, int start)
    {
        for (var index = 0; index < fileIds.Count; index++)
        {
            db.NoteAttachments.Add(NoteAttachment.Create(noteId, fileIds[index], start + index));
        }
    }

    /// <summary>Os arquivos tirados da nota numa correção: o registro agora, os bytes depois (evento).</summary>
    private async Task RemoveFilesAsync(List<NoteAttachment> attachments, CancellationToken cancellationToken)
    {
        if (attachments.Count == 0)
        {
            return;
        }

        var fileIds = attachments.Select(attachment => attachment.FileId).ToList();
        var stored = await db.StoredFiles.Where(file => fileIds.Contains(file.Id)).ToListAsync(cancellationToken);
        db.NoteAttachments.RemoveRange(attachments);
        foreach (var file in stored)
        {
            file.Delete();
        }

        db.StoredFiles.RemoveRange(stored);
    }
}
