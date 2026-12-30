import type { PDFDocumentProxy } from "pdfjs-dist";
import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from "react";
import { EditMarks, PageCanvas } from "@foundation/ui/composed/pdf-editor-page";
import {
  boundsOf,
  labelOf,
  movedEdit,
  resizedEdit,
  type MeasureText,
  type PdfEdit,
  type PdfPageSize,
  type PdfPoint,
} from "@foundation/ui/lib/pdf-edit";
import { pageText } from "@foundation/ui/lib/pdf-edit-page";
import { textAt, type PdfTextRun } from "@foundation/ui/lib/pdf-edit-text";
import { createdEdit, type PdfEditTool } from "@foundation/ui/lib/pdf-edit-tools";
import { cn } from "@foundation/ui/lib/utils";

type Gesture =
  | { type: "create"; from: PdfPoint; to: PdfPoint }
  | { type: "move" | "resize"; from: PdfPoint; origin: PdfEdit };

type PdfEditorStageProps = {
  pdf: PDFDocumentProxy;
  page: number;
  size: PdfPageSize;
  zoom: number;
  edits: readonly PdfEdit[];
  selected: string | null;
  tool: PdfEditTool;
  measure: MeasureText;
  disabled: boolean;
  onSelect: (id: string | null) => void;
  onCreate: (edit: PdfEdit) => void;
  /** `tag` junta os passos do mesmo arraste num desfazer só. */
  onChange: (edit: PdfEdit, tag: string) => void;
  onSettle: () => void;
  onRemove: (id: string) => void;
};

const STEPS: Record<string, PdfPoint> = {
  ArrowLeft: { x: -1, y: 0 },
  ArrowRight: { x: 1, y: 0 },
  ArrowUp: { x: 0, y: -1 },
  ArrowDown: { x: 0, y: 1 },
};

/**
 * A página com as edições por cima, no mesmo sistema de medida do PDF (pontos). Com uma ferramenta, clicar ou arrastar
 * cria; com "Selecionar", arrasta e ajusta. Pelo teclado: Enter na página põe a edição no meio, as setas movem a
 * escolhida (Shift anda mais), Delete tira.
 */
export function PdfEditorStage({
  pdf,
  page,
  size,
  zoom,
  edits,
  selected,
  tool,
  measure,
  disabled,
  onSelect,
  onCreate,
  onChange,
  onSettle,
  onRemove,
}: PdfEditorStageProps) {
  const svg = useRef<SVGSVGElement | null>(null);
  const [gesture, setGesture] = useState<Gesture | null>(null);
  const [text, setText] = useState<{ page: number; runs: PdfTextRun[] } | null>(null);
  const [hover, setHover] = useState<PdfTextRun | null>(null);
  const runs = text?.page === page ? text.runs : [];
  const picksText = tool === "replace" || tool === "erase" || tool === "critical" || tool === "frame";
  const here = edits.filter((edit) => edit.page === page);

  useEffect(() => {
    let cancelled = false;
    void pdf
      .getPage(page)
      .then(pageText)
      .then((found) => {
        if (!cancelled) setText({ page, runs: found });
      })
      // Sem o texto, a pessoa ainda marca a área com o mouse.
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [pdf, page]);

  const point = (event: PointerEvent): PdfPoint => {
    const box = svg.current!.getBoundingClientRect();
    return {
      x: ((event.clientX - box.left) / (box.width || 1)) * size.width,
      y: ((event.clientY - box.top) / (box.height || 1)) * size.height,
    };
  };
  const create = (from: PdfPoint, to: PdfPoint) => {
    const edit = createdEdit({ tool, id: crypto.randomUUID(), page, size, from, to, runs });
    if (edit) onCreate(edit);
  };

  const onPointerDown = (event: PointerEvent<SVGSVGElement>) => {
    if (disabled || event.button !== 0) return;
    const from = point(event);
    if (tool !== "select") {
      event.currentTarget.setPointerCapture?.(event.pointerId);
      setGesture({ type: "create", from, to: from });
      return;
    }
    const target = event.target as Element;
    const id = target.closest<SVGElement>("[data-edit]")?.dataset.edit ?? null;
    onSelect(id);
    const origin = here.find((edit) => edit.id === id);
    if (!origin) return;
    event.currentTarget.setPointerCapture?.(event.pointerId);
    setGesture({ type: target.closest("[data-handle]") ? "resize" : "move", from, origin });
  };
  const onPointerMove = (event: PointerEvent<SVGSVGElement>) => {
    const at = point(event);
    if (!gesture) {
      if (picksText) setHover(textAt(runs, at));
      return;
    }
    if (gesture.type === "create") {
      setGesture({ ...gesture, to: at });
      return;
    }
    const { origin, from, type } = gesture;
    const by = { x: at.x - from.x, y: at.y - from.y };
    // Um toque que tremeu não é arraste.
    if (Math.hypot(by.x, by.y) * zoom < 3) return;
    onChange(
      type === "resize" ? resizedEdit(origin, at, size) : movedEdit(origin, by, size, measure),
      `${type}:${origin.id}`,
    );
  };
  const onPointerUp = () => {
    if (gesture?.type === "create") create(gesture.from, gesture.to);
    else if (gesture) onSettle();
    setGesture(null);
    setHover(null);
  };

  const onKeyDown = (event: KeyboardEvent<SVGSVGElement>) => {
    if (disabled) return;
    const focused = (event.target as Element).closest<SVGElement>("[data-edit]")?.dataset.edit;
    const edit = here.find(({ id }) => id === (focused ?? selected));
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      const middle = { x: size.width / 2, y: size.height / 2 };
      if (focused) onSelect(focused);
      else if (tool !== "select")
        create(middle, { x: middle.x + size.width * 0.1, y: middle.y + size.height * 0.04 });
      return;
    }
    if (!edit) return;
    const step = STEPS[event.key];
    if (step) {
      event.preventDefault();
      event.stopPropagation();
      const by = event.shiftKey ? 10 : 1;
      onChange(movedEdit(edit, { x: step.x * by, y: step.y * by }, size, measure), `keys:${edit.id}`);
    } else if (event.key === "Delete" || event.key === "Backspace") {
      event.preventDefault();
      event.stopPropagation();
      onRemove(edit.id);
    }
  };

  const draft =
    gesture?.type === "create"
      ? createdEdit({ tool, id: "draft", page, size, from: gesture.from, to: gesture.to, runs })
      : null;
  const hairline = 1 / zoom;

  return (
    <div
      className="relative mx-auto bg-white shadow-md"
      style={{ width: size.width * zoom, height: size.height * zoom }}
    >
      <PageCanvas pdf={pdf} page={page} zoom={zoom} />
      {/* A folha recebe o ponteiro e o teclado: é a área de trabalho do editor. */}
      <svg
        ref={svg}
        viewBox={`0 0 ${size.width} ${size.height}`}
        role="application"
        aria-label={`Página ${page}: área de edição`}
        tabIndex={0}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={() => setGesture(null)}
        onPointerLeave={() => setHover(null)}
        onKeyDown={onKeyDown}
        className={cn(
          "absolute inset-0 size-full outline-none select-none focus-visible:ring-2 focus-visible:ring-ring",
          tool !== "select" && "cursor-crosshair touch-none",
        )}
      >
        {here.map((edit) => {
          const box = boundsOf(edit, measure);
          const active = edit.id === selected;
          const pad = 3 * hairline;
          return (
            <g
              key={edit.id}
              data-edit={edit.id}
              role="button"
              tabIndex={0}
              aria-label={labelOf(edit)}
              aria-pressed={active}
              onFocus={() => onSelect(edit.id)}
              className={cn("group outline-none", tool === "select" && "cursor-move touch-none")}
            >
              <EditMarks edit={edit} measure={measure} />
              <rect
                x={box.x - pad}
                y={box.y - pad}
                width={box.width + pad * 2}
                height={box.height + pad * 2}
                fill="transparent"
                strokeWidth={1.5 * hairline}
                strokeDasharray={active ? undefined : `${4 * hairline} ${3 * hairline}`}
                className={cn(
                  "group-focus-visible:stroke-ring",
                  active
                    ? "stroke-ring"
                    : edit.kind === "erase" || edit.kind === "replace"
                      ? "stroke-muted-foreground/60"
                      : "stroke-transparent",
                )}
              />
              {active && !disabled && ("area" in edit || edit.kind === "arrow") ? (
                <circle
                  data-handle
                  cx={edit.kind === "arrow" ? edit.to.x : box.x + box.width}
                  cy={edit.kind === "arrow" ? edit.to.y : box.y + box.height}
                  r={7 * hairline}
                  strokeWidth={2 * hairline}
                  className="cursor-nwse-resize fill-background stroke-ring"
                />
              ) : null}
            </g>
          );
        })}
        {draft ? (
          <g opacity={0.7} pointerEvents="none">
            <EditMarks edit={draft} measure={measure} />
            <rect {...boundsOf(draft, measure)} fill="none" strokeWidth={hairline} className="stroke-ring" />
          </g>
        ) : null}
        {hover && picksText && !gesture ? (
          <rect {...hover.area} pointerEvents="none" className="fill-ring/25" />
        ) : null}
      </svg>
    </div>
  );
}
