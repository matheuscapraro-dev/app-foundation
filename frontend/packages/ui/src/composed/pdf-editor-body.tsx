import { Redo2Icon, Undo2Icon, XIcon } from "lucide-react";
import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from "react";
import { Button } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import { Hint } from "@foundation/ui/composed/hint";
import { PdfEditorPanel, type PdfReadyNote } from "@foundation/ui/composed/pdf-editor-panel";
import { PdfEditorStage } from "@foundation/ui/composed/pdf-editor-stage";
import { PdfEditorPages, PdfEditorTools } from "@foundation/ui/composed/pdf-editor-tools";
import { usePdfEdits } from "@foundation/ui/hooks/use-pdf-edits";
import type { PdfEdit } from "@foundation/ui/lib/pdf-edit";
import { openPdfForEdit, rasterizePage, type PdfEditSource } from "@foundation/ui/lib/pdf-edit-page";
import { createdEdit, type PdfEditTool } from "@foundation/ui/lib/pdf-edit-tools";

export type PdfEditorProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** O endereço do PDF **sem** as edições de `initialEdits`. */
  src: string;
  /** O nome do arquivo novo, e o título da janela. */
  name: string;
  /** As edições salvas da outra vez, para continuar de onde parou. */
  initialEdits?: readonly PdfEdit[];
  readyNotes?: readonly PdfReadyNote[];
  /**
   * Guarda o PDF novo (com as edições já gravadas nele) e a lista delas. A janela fecha quando a promessa resolve; se
   * rejeitar, a mensagem do erro aparece e nada se perde.
   */
  onSave: (result: { file: File; edits: PdfEdit[] }) => Promise<void>;
  /** Escrito miúdo na margem de baixo de cada página do arquivo novo ("Rev. 2 · 24/12/2026"). */
  stamp?: string;
  /** O verbo do botão de salvar. Padrão: "Salvar PDF". */
  saveLabel?: string;
};

const [MIN_ZOOM, MAX_ZOOM] = [0.1, 6];

type PdfEditorBodyProps = PdfEditorProps & {
  saving: boolean;
  onSaving: (saving: boolean) => void;
  onDirty: (dirty: boolean) => void;
  onAskClose: () => void;
  onDone: () => void;
};

/** O editor em si, dentro da janela: abre o PDF, junta as edições e grava o arquivo novo. */
export function PdfEditorBody({
  src,
  name,
  initialEdits,
  readyNotes = [],
  onSave,
  stamp,
  saveLabel = "Salvar PDF",
  saving,
  onSaving,
  onDirty,
  onAskClose,
  onDone,
}: PdfEditorBodyProps) {
  const [source, setSource] = useState<PdfEditSource | null>(null);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const [tool, setTool] = useState<PdfEditTool>("select");
  const [selected, setSelected] = useState<string | null>(null);
  const [fresh, setFresh] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const [zoom, setZoom] = useState<number | null>(null);
  const [fit, setFit] = useState(1);
  const [error, setError] = useState<string | null>(null);
  const area = useRef<HTMLDivElement | null>(null);
  const { edits, change, settle, undo, redo, canUndo, canRedo } = usePdfEdits(initialEdits);

  useEffect(() => {
    const job = new AbortController();
    let opened: PdfEditSource | null = null;
    openPdfForEdit(src, job.signal).then(
      (next) => {
        opened = next;
        if (job.signal.aborted) next.close();
        else setSource(next);
      },
      () => {
        if (!job.signal.aborted) setFailed(true);
      },
    );
    return () => {
      job.abort();
      opened?.close();
    };
  }, [src, attempt]);

  useEffect(() => onDirty(canUndo), [canUndo, onDirty]);

  const size = source?.pages[page - 1];
  // A folha inteira cabe na área até a pessoa escolher o zoom.
  useEffect(() => {
    const host = area.current;
    if (!host || !size) return;
    const measureFit = () => {
      const [width, height] = [host.clientWidth - 24, host.clientHeight - 76];
      if (width > 0 && height > 0)
        setFit(Math.max(MIN_ZOOM, Math.min(width / size.width, height / size.height, 2)));
    };
    measureFit();
    const observer = new ResizeObserver(measureFit);
    observer.observe(host);
    return () => observer.disconnect();
  }, [size]);

  const scale = zoom ?? fit;

  const create = useCallback(
    (edit: PdfEdit) => {
      change((list) => [...list, edit]);
      setSelected(edit.id);
      setFresh(edit.id);
      // Criou, já ajusta: o texto ao lado e o arraste na página.
      setTool("select");
    },
    [change],
  );
  const replace = useCallback(
    (edit: PdfEdit, tag: string) =>
      change((list) => list.map((other) => (other.id === edit.id ? edit : other)), tag),
    [change],
  );
  const remove = (id: string) => {
    change((list) => list.filter((edit) => edit.id !== id));
    setSelected(null);
  };
  const addReady = (note: PdfReadyNote) => {
    if (!size) return;
    const from = { x: size.width * 0.05, y: size.height * 0.06 };
    const base = createdEdit({ tool: "note", id: crypto.randomUUID(), page, size, from, to: from, runs: [] });
    if (base?.kind === "note") create({ ...base, text: note.text });
  };

  const save = async () => {
    if (!source) return;
    setError(null);
    onSaving(true);
    try {
      const { writePdf } = await import("@foundation/ui/lib/pdf-edit-write");
      // Nota sem texto não diz nada: fica de fora.
      const kept = edits.filter((edit) => edit.kind !== "note" || edit.text.trim() !== "");
      const bytes = await writePdf({
        source: source.bytes,
        edits: kept,
        pages: source.pages,
        font: source.font,
        rasterize: (number, removed) => rasterizePage(source.document, number, removed),
        stamp,
        title: name.replace(/\.pdf$/i, ""),
      });
      const file = new File([bytes.slice().buffer], name, { type: "application/pdf" });
      await onSave({ file, edits: kept });
      onSaving(false);
      onDone();
    } catch (cause) {
      onSaving(false);
      setError(
        cause instanceof Error && cause.message ? cause.message : "Não deu para salvar o PDF. Tente de novo.",
      );
    }
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const typing = (event.target as Element).closest("input, textarea") !== null;
    if (typing || saving) return;
    const key = event.key.toLowerCase();
    if ((event.ctrlKey || event.metaKey) && (key === "z" || key === "y")) {
      event.preventDefault();
      if (key === "y" || event.shiftKey) redo();
      else undo();
    } else if (event.key === "Escape" && (tool !== "select" || selected)) {
      // Esc solta a ferramenta e a seleção antes de pedir para fechar.
      event.preventDefault();
      event.stopPropagation();
      setTool("select");
      setSelected(null);
    }
  };

  return (
    // O atalho vale para a janela inteira; cada controle continua com o próprio teclado.
    // eslint-disable-next-line jsx-a11y/no-static-element-interactions
    <div onKeyDown={onKeyDown} className="flex min-h-0 flex-1 flex-col">
      <header className="flex items-center gap-1 border-b px-2 py-1.5 pt-[max(0.375rem,env(safe-area-inset-top))] sm:px-3">
        <p aria-hidden className="min-w-0 flex-1 truncate text-sm font-medium sm:text-base">
          Editar {name}
        </p>
        <Hint label="Desfazer (Ctrl + Z)">
          <Button
            variant="ghost"
            size="icon"
            aria-label="Desfazer"
            disabled={!canUndo || saving}
            onClick={undo}
          >
            <Undo2Icon />
          </Button>
        </Hint>
        <Hint label="Refazer (Ctrl + Y)">
          <Button
            variant="ghost"
            size="icon"
            aria-label="Refazer"
            disabled={!canRedo || saving}
            onClick={redo}
          >
            <Redo2Icon />
          </Button>
        </Hint>
        <Button
          size="sm"
          disabled={!source || saving || !canUndo}
          aria-busy={saving}
          onClick={() => void save()}
        >
          {saving ? <Spinner data-icon="inline-start" /> : null}
          {saving ? "Salvando…" : saveLabel}
        </Button>
        <Button variant="ghost" size="icon" aria-label="Fechar" disabled={saving} onClick={onAskClose}>
          <XIcon />
        </Button>
      </header>

      <PdfEditorTools
        tool={tool}
        disabled={!source || saving}
        onTool={(next) => {
          setTool(next);
          if (next !== "select") setSelected(null);
        }}
      />

      {error ? (
        <p role="alert" className="border-b bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {error}
        </p>
      ) : null}

      <div className="flex min-h-0 flex-1 flex-col md:flex-row">
        <div className="relative min-h-0 min-w-0 flex-1 bg-muted/60">
          <div ref={area} className="absolute inset-0 overflow-auto p-3 pb-16">
            {source && size ? (
              <PdfEditorStage
                pdf={source.document}
                page={page}
                size={size}
                zoom={scale}
                edits={edits}
                selected={selected}
                tool={tool}
                measure={source.measure}
                disabled={saving}
                onSelect={setSelected}
                onCreate={create}
                onChange={replace}
                onSettle={settle}
                onRemove={remove}
              />
            ) : failed ? (
              <div role="alert" className="grid justify-items-center gap-3 py-16 text-center text-sm">
                <p className="font-medium">O PDF não abriu para editar</p>
                <Button
                  variant="outline"
                  onClick={() => {
                    setFailed(false);
                    setAttempt((value) => value + 1);
                  }}
                >
                  Tentar de novo
                </Button>
              </div>
            ) : (
              <p role="status" className="flex items-center justify-center gap-2 py-16 text-sm">
                <Spinner aria-hidden /> Abrindo o PDF…
              </p>
            )}
          </div>
          {source ? (
            <PdfEditorPages
              page={page}
              count={source.pages.length}
              scale={scale}
              onPage={setPage}
              onZoom={(factor) => setZoom(Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, scale * factor)))}
              onFit={() => setZoom(null)}
            />
          ) : null}
        </div>

        <PdfEditorPanel
          edits={edits}
          selected={selected}
          fresh={fresh}
          tool={tool}
          readyNotes={readyNotes}
          pageCount={source?.pages.length ?? 0}
          disabled={!source || saving}
          onChange={replace}
          onRemove={remove}
          onOpen={(edit) => {
            setTool("select");
            setPage(edit.page);
            setSelected(edit.id);
          }}
          onReadyNote={addReady}
        />
      </div>
    </div>
  );
}
