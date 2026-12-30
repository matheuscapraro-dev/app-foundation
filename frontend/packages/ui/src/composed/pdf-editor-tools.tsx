import {
  CircleAlertIcon,
  EraserIcon,
  MousePointer2Icon,
  MoveUpRightIcon,
  RadicalIcon,
  SquareIcon,
  StickyNoteIcon,
  TextCursorInputIcon,
  ZoomInIcon,
  ZoomOutIcon,
  type LucideIcon,
} from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { Hint } from "@foundation/ui/composed/hint";
import type { PdfEditTool } from "@foundation/ui/lib/pdf-edit-tools";

const TOOLS: { id: PdfEditTool; label: string; icon: LucideIcon }[] = [
  {
    id: "select",
    label: "Selecionar",
    icon: MousePointer2Icon,
  },
  { id: "note", label: "Nota", icon: StickyNoteIcon },
  {
    id: "replace",
    label: "Trocar texto",
    icon: TextCursorInputIcon,
  },
  {
    id: "erase",
    label: "Apagar",
    icon: EraserIcon,
  },
  {
    id: "roughness",
    label: "Rugosidade",
    icon: RadicalIcon,
  },
  {
    id: "critical",
    label: "Medida crítica",
    icon: CircleAlertIcon,
  },
  {
    id: "arrow",
    label: "Seta",
    icon: MoveUpRightIcon,
  },
  { id: "frame", label: "Destaque", icon: SquareIcon },
];

type PdfEditorToolsProps = { tool: PdfEditTool; disabled: boolean; onTool: (tool: PdfEditTool) => void };

export function PdfEditorTools({ tool, disabled, onTool }: PdfEditorToolsProps) {
  return (
    <div
      role="toolbar"
      aria-label="Ferramentas"
      className="flex shrink-0 [scrollbar-width:none] gap-1 overflow-x-auto border-b px-2 py-1.5 sm:px-3"
    >
      {TOOLS.map(({ id, label, icon: Icon }) => (
        <Button
          key={id}
          variant={tool === id ? "secondary" : "ghost"}
          size="sm"
          className="shrink-0"
          aria-pressed={tool === id}
          disabled={disabled}
          onClick={() => onTool(id)}
        >
          <Icon />
          {label}
        </Button>
      ))}
    </div>
  );
}

const ZOOM_STEP = 1.25;

type PdfEditorPagesProps = {
  page: number;
  count: number;
  scale: number;
  onPage: (page: number) => void;
  onZoom: (factor: number) => void;
  onFit: () => void;
};

/** A página e o zoom, por cima da folha, ao alcance do polegar. */
export function PdfEditorPages({ page, count, scale, onPage, onZoom, onFit }: PdfEditorPagesProps) {
  return (
    <div className="absolute bottom-3 left-1/2 flex -translate-x-1/2 items-center gap-1 rounded-full border bg-background px-2 py-1 shadow-sm">
      {count > 1 ? (
        <>
          <Button
            variant="ghost"
            size="sm"
            disabled={page === 1}
            aria-label="Página anterior"
            onClick={() => onPage(page - 1)}
          >
            ‹
          </Button>
          <span className="text-xs whitespace-nowrap tabular-nums" aria-live="polite">
            {page} de {count}
          </span>
          <Button
            variant="ghost"
            size="sm"
            disabled={page === count}
            aria-label="Próxima página"
            onClick={() => onPage(page + 1)}
          >
            ›
          </Button>
        </>
      ) : null}
      <Button variant="ghost" size="icon-sm" aria-label="Afastar" onClick={() => onZoom(1 / ZOOM_STEP)}>
        <ZoomOutIcon />
      </Button>
      <Hint label="Ver a página inteira">
        <Button
          variant="ghost"
          size="sm"
          className="tabular-nums"
          aria-label={`Zoom em ${Math.round(scale * 100)}%: ver a página inteira`}
          onClick={() => onFit()}
        >
          {Math.round(scale * 100)}%
        </Button>
      </Hint>
      <Button variant="ghost" size="icon-sm" aria-label="Aproximar" onClick={() => onZoom(ZOOM_STEP)}>
        <ZoomInIcon />
      </Button>
    </div>
  );
}
