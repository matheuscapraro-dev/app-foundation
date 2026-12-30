import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { useDeleteNote } from "@foundation/app-shell/notes/api";

const ConfirmDialog = lazyOverlay(() =>
  import("@foundation/ui/composed/confirm-dialog").then((module) => module.ConfirmDialog),
);

/** O que se pede para apagar: a nota e quantos arquivos vão junto (a confirmação conta isso). */
export type NoteToDelete = { id: string; files: number };

/**
 * Confirma antes de apagar uma nota, dizendo o que some junto. `note` continua preenchida enquanto a
 * janela fecha, para o texto não sumir no meio da animação.
 */
export function DeleteNoteDialog({
  target,
  note,
  open,
  onClose,
}: {
  target: string;
  note: NoteToDelete | null;
  open: boolean;
  onClose: () => void;
}) {
  const deleteNote = useDeleteNote(target);
  const files = note?.files ?? 0;

  return (
    <ConfirmDialog
      open={open}
      onOpenChange={(next) => {
        if (!next) onClose();
      }}
      title="Apagar a nota?"
      description={
        files > 0
          ? `A nota e ${files === 1 ? "o arquivo que veio nela somem" : `os ${files} arquivos que vieram nela somem`} para toda a equipe. Se precisar, dá para restaurar pela auditoria.`
          : "A nota some para toda a equipe. Se precisar, dá para restaurar pela auditoria."
      }
      confirmLabel="Apagar"
      destructive
      pending={deleteNote.isPending}
      onConfirm={() => {
        if (note) deleteNote.mutate(note.id, { onSuccess: onClose });
      }}
    />
  );
}
