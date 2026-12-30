import { StickyNoteIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { PdfEditorFields } from "@foundation/ui/composed/pdf-editor-fields";
import { labelOf, removesContent, type PdfEdit } from "@foundation/ui/lib/pdf-edit";
import { PDF_TOOL_HINTS, type PdfEditTool } from "@foundation/ui/lib/pdf-edit-tools";

/** Uma nota pronta que o app oferece ("Tolerância geral"): um clique põe na página. */
export type PdfReadyNote = { label: string; text: string };

type PdfEditorPanelProps = {
  edits: readonly PdfEdit[];
  selected: string | null;
  /** A edição recém-criada. */
  fresh: string | null;
  tool: PdfEditTool;
  readyNotes: readonly PdfReadyNote[];
  pageCount: number;
  disabled: boolean;
  onChange: (edit: PdfEdit, tag: string) => void;
  onRemove: (id: string) => void;
  /** Escolheu na lista: a página dela aparece com ela selecionada. */
  onOpen: (edit: PdfEdit) => void;
  onReadyNote: (note: PdfReadyNote) => void;
};

/** Ao lado da folha (embaixo, no celular): os campos da edição escolhida, as notas prontas e tudo o que já foi posto. */
export function PdfEditorPanel({
  edits,
  selected,
  fresh,
  tool,
  readyNotes,
  pageCount,
  disabled,
  onChange,
  onRemove,
  onOpen,
  onReadyNote,
}: PdfEditorPanelProps) {
  const chosen = edits.find((edit) => edit.id === selected) ?? null;
  const asImage = new Set(edits.filter(removesContent).map((edit) => edit.page)).size;
  return (
    <aside
      aria-label="Edições"
      className="grid max-h-[42dvh] shrink-0 grid-cols-[minmax(0,1fr)] content-start gap-4 overflow-y-auto border-t p-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] md:max-h-none md:w-72 md:border-t-0 md:border-l"
    >
      {chosen ? (
        <PdfEditorFields
          edit={chosen}
          disabled={disabled}
          fresh={chosen.id === fresh}
          onChange={onChange}
          onRemove={() => onRemove(chosen.id)}
        />
      ) : (
        <p className="text-sm text-muted-foreground">{PDF_TOOL_HINTS[tool]}</p>
      )}

      {readyNotes.length > 0 && !chosen ? (
        <section aria-label="Notas prontas" className="grid gap-1.5">
          <h3 className="text-sm font-medium">Notas prontas</h3>
          {readyNotes.map((note) => (
            <Button
              key={note.label}
              variant="outline"
              size="sm"
              className="justify-start"
              title={note.text}
              disabled={disabled}
              onClick={() => onReadyNote(note)}
            >
              <StickyNoteIcon />
              <span className="truncate">{note.label}</span>
            </Button>
          ))}
        </section>
      ) : null}

      {edits.length > 0 ? (
        <section aria-label="Neste PDF" className="grid grid-cols-[minmax(0,1fr)] gap-1.5">
          <h3 className="text-sm font-medium">Neste PDF ({edits.length})</h3>
          <ul className="grid gap-0.5">
            {edits.map((edit) => (
              <li key={edit.id}>
                <button
                  type="button"
                  aria-pressed={edit.id === selected}
                  onClick={() => onOpen(edit)}
                  className="w-full truncate rounded-md px-2 py-1.5 text-left text-sm outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50 aria-pressed:bg-muted aria-pressed:font-medium"
                >
                  {labelOf(edit)}
                  {pageCount > 1 ? <span className="text-muted-foreground"> · p. {edit.page}</span> : null}
                </button>
              </li>
            ))}
          </ul>
          {asImage > 0 ? (
            <p className="text-xs text-muted-foreground">
              O que foi apagado ou trocado sai de verdade do arquivo:{" "}
              {asImage === 1 ? "a página mexida vira" : "as páginas mexidas viram"} imagem, sem texto para
              copiar.
            </p>
          ) : null}
        </section>
      ) : null}
    </aside>
  );
}
