import { EllipsisIcon, PencilIcon, PinIcon, PinOffIcon, Trash2Icon } from "lucide-react";
import { lazy, Suspense, useState } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@foundation/ui/components/dropdown-menu";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { formatDateTime } from "@foundation/app-shell/lib/dates";
import { useEditNote, usePinNote } from "@foundation/app-shell/notes/api";
import type { NoteToDelete } from "@foundation/app-shell/notes/delete-note-dialog";
import { REMOVED_PERSON } from "@foundation/app-shell/notes/mentions";
import { NoteAttachments } from "@foundation/app-shell/notes/note-attachments";
import { NoteBody } from "@foundation/app-shell/notes/note-body";
import type { NoteItem } from "@foundation/app-shell/notes/types";
import { noteElementId } from "@foundation/app-shell/notes/use-focus-note";
import { timeAgo } from "@foundation/app-shell/notifications/model";

// O formulário de editar (com arquivos) só é baixado quando alguém vai corrigir uma nota.
const NoteForm = lazy(() =>
  import("@foundation/app-shell/notes/note-form").then((module) => ({ default: module.NoteForm })),
);

// O estado das menções (e o balão com cada pessoa) só aparece nas notas de quem escreveu com menção.
const MentionReceipts = lazy(() =>
  import("@foundation/app-shell/notes/mention-receipts").then((module) => ({
    default: module.MentionReceipts,
  })),
);

type NoteCardProps = {
  note: NoteItem;
  /** A nota acabou de ser aberta por um aviso: fica realçada por um instante. */
  highlighted?: boolean;
  /** Pede para apagar a nota (a confirmação fica com quem desenha a lista). */
  onDelete: (note: NoteToDelete) => void;
};

/** Uma nota: quem escreveu e quando, o texto com as menções, os arquivos, editar, fixar e apagar. */
export function NoteCard({ note, highlighted = false, onDelete }: NoteCardProps) {
  const [editing, setEditing] = useState(false);
  const pin = usePinNote(note.target);
  const who = note.author?.name ?? REMOVED_PERSON;

  return (
    <article
      id={noteElementId(note.id)}
      // Recebe o foco quando um aviso leva até aqui, para o leitor de tela ler a nota.
      tabIndex={-1}
      data-highlighted={highlighted || undefined}
      data-unread={note.mentionsYouUnread || undefined}
      className="scroll-mt-24 rounded-lg border bg-card p-3 shadow-xs transition-[background-color,box-shadow] duration-700 outline-none data-highlighted:bg-primary/5 data-highlighted:ring-2 data-highlighted:ring-primary data-unread:border-primary/40"
      aria-label={`Nota de ${who}`}
    >
      <header className="flex items-center gap-2">
        <p className="min-w-0 flex-1 truncate text-sm">
          <span className="font-medium">{who}</span>{" "}
          <time
            dateTime={note.createdAt}
            title={formatDateTime(note.createdAt)}
            className="text-xs text-muted-foreground"
          >
            {timeAgo(note.createdAt)}
          </time>
          {note.editedAt ? <span className="text-xs text-muted-foreground"> · editada</span> : null}
        </p>
        {note.pinned ? <PinIcon className="size-3.5 shrink-0 text-primary" aria-label="Fixada" /> : null}
        <DropdownMenu>
          <DropdownMenuTrigger
            render={<Button variant="ghost" size="icon-xs" aria-label={`Ações da nota de ${who}`} />}
          >
            <EllipsisIcon />
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="min-w-44">
            <DropdownMenuItem onClick={() => pin.mutate({ id: note.id, pinned: !note.pinned })}>
              {note.pinned ? <PinOffIcon /> : <PinIcon />}
              {note.pinned ? "Soltar do topo" : "Fixar no topo"}
            </DropdownMenuItem>
            {note.canEdit ? (
              <>
                <DropdownMenuItem onClick={() => setEditing(true)}>
                  <PencilIcon />
                  Editar
                </DropdownMenuItem>
                <DropdownMenuItem
                  variant="destructive"
                  onClick={() => onDelete({ id: note.id, files: note.files.length })}
                >
                  <Trash2Icon />
                  Apagar
                </DropdownMenuItem>
              </>
            ) : null}
          </DropdownMenuContent>
        </DropdownMenu>
      </header>
      {editing ? (
        <NoteEditor note={note} onClose={() => setEditing(false)} />
      ) : note.body ? (
        <NoteBody body={note.body} mentions={note.mentioned} className="mt-1.5" />
      ) : null}
      {/* Editando, os arquivos ficam no próprio formulário, para tirar ou pôr outros. */}
      {editing ? null : <NoteAttachments noteId={note.id} files={note.files} className="mt-2" />}
      {/* Só quem escreveu recebe o estado das menções. */}
      {!editing && note.receipts?.length ? (
        <Suspense fallback={<div className="mt-1.5 h-6" />}>
          <MentionReceipts receipts={note.receipts} mentions={note.mentioned} className="mt-1.5" />
        </Suspense>
      ) : null}
    </article>
  );
}

function NoteEditor({ note, onClose }: { note: NoteItem; onClose: () => void }) {
  const edit = useEditNote(note.target);

  return (
    <Suspense fallback={<Skeleton className="mt-2 h-32 w-full rounded-lg" />}>
      <NoteForm
        target={note.target}
        initial={note}
        label="Editar nota"
        submitLabel="Salvar"
        pending={edit.isPending}
        onCancel={onClose}
        autoFocus
        className="mt-2"
        onSubmit={({ body, fileIds, filesChanged }, { fail }) => {
          if (body === note.body && !filesChanged) return onClose();
          // Sem mudança nos arquivos, vai só o texto: a nota mantém os que tem.
          edit.mutate(
            { id: note.id, body, fileIds: filesChanged ? fileIds : undefined },
            { onSuccess: onClose, onError: fail },
          );
        }}
      />
    </Suspense>
  );
}
