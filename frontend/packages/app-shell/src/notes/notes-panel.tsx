import { useQuery } from "@tanstack/react-query";
import { NotebookPenIcon } from "lucide-react";
import { useEffect, useState } from "react";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { cn } from "@foundation/ui/lib/utils";
import { QueryError } from "@foundation/app-shell/components/query-error";
import { useMe } from "@foundation/app-shell/identity/session";
import { notifySuccess } from "@foundation/app-shell/lib/notify";
import {
  NotesSourceProvider,
  notesOptions,
  useNotesSource,
  useReadNoteMentions,
  useWriteNote,
  type NotesSource,
} from "@foundation/app-shell/notes/api";
import { DeleteNoteDialog, type NoteToDelete } from "@foundation/app-shell/notes/delete-note-dialog";
import { NoteCard } from "@foundation/app-shell/notes/note-card";
import { NoteForm } from "@foundation/app-shell/notes/note-form";
import { useFocusNote } from "@foundation/app-shell/notes/use-focus-note";

type NotesPanelProps = {
  /** O registro das notas (`app/tipo/id`, a mesma referência que o servidor confere). */
  target: string;
  /** A nota que um aviso pediu para abrir (o `?note=` do link): a página rola até ela e a realça. */
  focusNoteId?: string;
  /** O texto do vazio, no idioma do registro ("Nenhuma nota nesta tarefa ainda."). */
  emptyText?: string;
  /**
   * As notas de outro app, pelo repasse das rotas dele neste app (as da cotação na oportunidade, por
   * exemplo). Sem ela, as notas são do próprio app.
   */
  source?: NotesSource;
  className?: string;
};

/**
 * As notas de um registro: o campo de escrever (com "@" para marcar alguém e arquivos colados, soltos
 * ou escolhidos) e a lista, fixadas primeiro. Quem foi marcado e abre o registro lê as menções dali
 * (o sino baixa e quem marcou vê o recibo). Quem só lê não vê o campo.
 */
export function NotesPanel({ source, ...props }: NotesPanelProps) {
  if (!source) return <NotesPanelContent {...props} />;
  return (
    <NotesSourceProvider value={source}>
      <NotesPanelContent {...props} />
    </NotesSourceProvider>
  );
}

function NotesPanelContent({
  target,
  focusNoteId,
  emptyText = "Nenhuma nota aqui ainda. Escreva o que foi combinado para a equipe ver.",
  className,
}: Omit<NotesPanelProps, "source">) {
  const me = useMe();
  const { api } = useNotesSource();
  const notes = useQuery(notesOptions(target, api));
  const write = useWriteNote(target);
  const readMentions = useReadNoteMentions(target);
  const [deleting, setDeleting] = useState<{ note: NoteToDelete | null; open: boolean }>({
    note: null,
    open: false,
  });
  const highlighted = useFocusNote(focusNoteId, notes.data?.items);

  // Abriu o registro com menção não lida: ela fica lida (uma vez por mudança, não a cada releitura).
  const unread = notes.data?.items.some((note) => note.mentionsYouUnread) ?? false;
  const { mutate: markRead, isPending: marking } = readMentions;
  useEffect(() => {
    if (unread && !marking) markRead();
  }, [unread, marking, markRead]);

  return (
    <section aria-label="Notas" className={cn("grid gap-3", className)}>
      {notes.data?.canWrite ? (
        <NoteForm
          target={target}
          draftKey={`${me.id}.${target}`}
          label="Escrever nota"
          submitLabel="Salvar nota"
          pending={write.isPending}
          onSubmit={({ body, fileIds }, { done, fail }) =>
            write.mutate(
              { body, fileIds },
              {
                onSuccess: () => {
                  done();
                  notifySuccess("Nota salva.");
                },
                onError: fail,
              },
            )
          }
        />
      ) : null}

      {notes.isPending ? (
        <div className="grid gap-3" aria-busy="true" aria-label="Carregando notas">
          <Skeleton className="h-20 w-full rounded-lg" />
          <Skeleton className="h-20 w-full rounded-lg" />
        </div>
      ) : notes.isError ? (
        <QueryError
          title="Não foi possível carregar as notas."
          error={notes.error}
          onRetry={() => void notes.refetch()}
        />
      ) : notes.data.items.length === 0 ? (
        <p className="flex items-center gap-2 rounded-lg border border-dashed p-4 text-sm text-muted-foreground">
          <NotebookPenIcon className="size-4 shrink-0" aria-hidden="true" />
          {emptyText}
        </p>
      ) : (
        <ul className="grid gap-3">
          {notes.data.items.map((note) => (
            <li key={note.id}>
              <NoteCard
                note={note}
                highlighted={highlighted === note.id}
                onDelete={(toDelete) => setDeleting({ note: toDelete, open: true })}
              />
            </li>
          ))}
        </ul>
      )}

      <DeleteNoteDialog
        target={target}
        note={deleting.note}
        open={deleting.open}
        onClose={() => setDeleting((current) => ({ ...current, open: false }))}
      />
    </section>
  );
}
