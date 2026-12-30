import { PaperclipIcon, UploadIcon } from "lucide-react";
import { useId, useRef, useState, type ClipboardEvent, type DragEvent, type KeyboardEvent } from "react";
import { Button } from "@foundation/ui/components/button";
import { Kbd } from "@foundation/ui/components/kbd";
import { MentionTextarea } from "@foundation/ui/composed/mention-textarea";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import { cn } from "@foundation/ui/lib/utils";
import { acceptAttribute, nameForPasted, pastedFiles } from "@foundation/app-shell/files/model";
import { errorMessage } from "@foundation/app-shell/http/errors";
import { NoOneToMention } from "@foundation/app-shell/notes/no-one-to-mention";
import { NoteFileTray } from "@foundation/app-shell/notes/note-file-tray";
import type { NoteFileItem, NotePerson } from "@foundation/app-shell/notes/types";
import { useNoteDraft } from "@foundation/app-shell/notes/use-note-draft";
import { useNoteFiles } from "@foundation/app-shell/notes/use-note-files";

const MAX_LENGTH = 10_000;

const hasFiles = (event: DragEvent) => event.dataTransfer.types.includes("Files");

/** O que o formulário entrega para salvar: o texto no formato da API e os arquivos, na ordem. */
export type NoteFormValue = { body: string; fileIds: string[]; filesChanged: boolean };

type NoteFormProps = {
  /** O registro da nota (`app/tipo/id`). */
  target: string;
  /** Na edição: o que a nota já tem. */
  initial?: {
    id: string;
    body: string;
    mentioned: readonly NotePerson[];
    files: readonly NoteFileItem[];
  };
  /** Guarda o texto neste aparelho até salvar (só na nota nova). */
  draftKey?: string;
  label: string;
  submitLabel: string;
  pending: boolean;
  /** Salva; `done` limpa o formulário, `fail` mostra o erro e deixa tudo para tentar de novo. */
  onSubmit: (value: NoteFormValue, outcome: { done: () => void; fail: (error: unknown) => void }) => void;
  onCancel?: () => void;
  autoFocus?: boolean;
  className?: string;
};

/**
 * Escrever (ou corrigir) uma nota. "@" marca alguém da equipe, que recebe um aviso. Arquivos
 * entram colados (um print com Ctrl+V), soltos em cima do campo ou pelo clipe, e começam a subir na
 * hora; com arquivo, o texto pode ficar em branco. Ctrl/⌘+Enter salva, Esc cancela a edição; se a
 * API recusar, o texto e os arquivos ficam para tentar de novo e o erro aparece embaixo do campo.
 */
export function NoteForm({
  target,
  initial,
  draftKey,
  label,
  submitLabel,
  pending,
  onSubmit,
  onCancel,
  autoFocus,
  className,
}: NoteFormProps) {
  const draft = useNoteDraft(initial?.body, initial?.mentioned, draftKey);
  const files = useNoteFiles(target, initial ? { noteId: initial.id, files: initial.files } : undefined);
  const isMobile = useIsMobile();
  const [error, setError] = useState<string>();
  const [dragging, setDragging] = useState(false);
  const picker = useRef<HTMLInputElement>(null);
  const id = useId();
  const text = draft.text.trim();
  const hasContent = text.length > 0 || files.fileIds.length > 0;
  const canSave = hasContent && !files.sending && !files.failed && !pending;

  const submit = () => {
    if (!canSave) return;
    onSubmit(
      { body: draft.body(), fileIds: files.fileIds, filesChanged: files.changed },
      {
        done: () => {
          draft.reset();
          files.clear();
        },
        fail: (failure) => setError(errorMessage(failure)),
      },
    );
  };

  const addFiles = (incoming: File[]) => {
    if (incoming.length === 0) return;
    setError(undefined);
    files.add(incoming);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      submit();
    }
    if (event.key === "Escape" && onCancel) onCancel();
  };

  const onPaste = (event: ClipboardEvent<HTMLTextAreaElement>) => {
    const pasted = pastedFiles(event.clipboardData);
    if (pasted.length === 0) return;
    event.preventDefault();
    addFiles(pasted.map((file) => nameForPasted(file)));
  };

  const saveLabel = pending ? "Salvando…" : files.sending ? "Enviando arquivos…" : submitLabel;

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        submit();
      }}
      aria-label={label}
      className={cn(
        "relative grid gap-2 rounded-lg border bg-card p-2 shadow-xs transition-colors focus-within:border-ring",
        dragging && "border-primary",
        className,
      )}
      onDragEnter={(event) => {
        if (hasFiles(event) && files.canUpload) setDragging(true);
      }}
      onDragOver={(event) => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = "copy";
      }}
      onDragLeave={(event) => {
        // Sair para um filho do formulário não é sair dele.
        if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setDragging(false);
      }}
      onDrop={(event) => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        setDragging(false);
        addFiles(Array.from(event.dataTransfer.files));
      }}
    >
      <label htmlFor={id} className="sr-only">
        {initial ? "Texto da nota" : "Nota"}
      </label>
      <MentionTextarea
        id={id}
        value={draft.text}
        onValueChange={(value) => {
          draft.setText(value);
          setError(undefined);
        }}
        people={draft.people}
        onMention={draft.addMention}
        emptyState={draft.alone ? <NoOneToMention /> : undefined}
        onKeyDown={onKeyDown}
        onPaste={onPaste}
        maxLength={MAX_LENGTH}
        rows={3}
        autoFocus={autoFocus}
        placeholder={
          isMobile || !files.canUpload
            ? "O que foi combinado? Use @ para chamar alguém da equipe."
            : "O que foi combinado? Use @ para chamar alguém da equipe e cole prints com Ctrl+V."
        }
        aria-invalid={error ? true : undefined}
        aria-describedby={`${id}-status`}
        className="min-h-20 resize-y border-0 bg-transparent shadow-none focus-visible:ring-0 dark:bg-transparent"
      />

      <NoteFileTray files={files.files} onRemove={files.remove} onRetry={files.retry} />

      <div className="flex flex-wrap items-center gap-2">
        <input
          ref={picker}
          type="file"
          multiple
          hidden
          accept={files.policy ? acceptAttribute(files.policy) : undefined}
          onChange={(event) => {
            addFiles(Array.from(event.target.files ?? []));
            // Escolher o mesmo arquivo de novo precisa disparar a troca.
            event.target.value = "";
          }}
        />
        {files.canUpload ? (
          <Button
            type="button"
            variant="ghost"
            size="sm"
            disabled={!files.policy}
            onClick={() => picker.current?.click()}
            className="text-muted-foreground"
          >
            <PaperclipIcon />
            Anexar
          </Button>
        ) : null}
        <p id={`${id}-status`} className="min-w-0 flex-1 text-xs" role={error ? "alert" : undefined}>
          {error ? (
            <span className="text-destructive">{error}</span>
          ) : files.failed ? (
            <span className="text-destructive">Tire ou tente de novo o arquivo que falhou para salvar.</span>
          ) : draft.restored && !initial ? (
            <span className="text-muted-foreground">Rascunho guardado da última vez.</span>
          ) : (
            <span className="hidden text-muted-foreground pointer-fine:inline">
              <Kbd>Ctrl</Kbd> + <Kbd>Enter</Kbd> para salvar
            </span>
          )}
        </p>
        <div className="ml-auto flex gap-2">
          {onCancel ? (
            <Button type="button" variant="ghost" size="sm" onClick={onCancel}>
              Cancelar
            </Button>
          ) : null}
          <Button type="submit" size="sm" disabled={!canSave}>
            {saveLabel}
          </Button>
        </div>
      </div>

      {dragging ? (
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-0 flex items-center justify-center gap-2 rounded-lg bg-background/90 text-sm font-medium text-primary"
        >
          <UploadIcon className="size-4" />
          Solte para anexar à nota
        </div>
      ) : null}
    </form>
  );
}
