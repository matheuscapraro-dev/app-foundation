import { useRef, type KeyboardEvent, type PointerEvent } from "react";
import { cn } from "@foundation/ui/lib/utils";
import type { ColumnWidth } from "@foundation/ui/hooks/use-column-width";

const STEP = 16;
const BIG_STEP = 64;

type ColumnResizeHandleProps = {
  column: ColumnWidth;
  /** O que a alça ajusta, para o leitor de tela ("Largura da lista"). */
  label: string;
  /**
   * De que lado da coluna a alça fica: `end` (borda direita de uma coluna à esquerda, arrastar para a
   * direita alarga) ou `start` (borda esquerda de uma coluna à direita, arrastar para a esquerda alarga).
   */
  edge?: "start" | "end";
  className?: string;
};

/**
 * A alça na borda de uma coluna para ajustar a largura dela: arrastar com o mouse ou o dedo, setas do
 * teclado (Shift anda mais), Home e End para o mínimo e o máximo, duplo clique (ou Enter) volta à
 * largura de fábrica. Fica por cima da borda; a coluna precisa ser `relative`.
 */
export function ColumnResizeHandle({ column, label, edge = "end", className }: ColumnResizeHandleProps) {
  const drag = useRef<{ x: number; width: number } | null>(null);
  const direction = edge === "end" ? 1 : -1;

  const onPointerDown = (event: PointerEvent<HTMLDivElement>) => {
    if (event.button !== 0) return;
    event.preventDefault();
    event.currentTarget.setPointerCapture(event.pointerId);
    drag.current = { x: event.clientX, width: column.width };
    document.documentElement.dataset.columnResizing = "";
  };
  const onPointerMove = (event: PointerEvent<HTMLDivElement>) => {
    if (!drag.current) return;
    column.setWidth(drag.current.width + (event.clientX - drag.current.x) * direction);
  };
  const stop = () => {
    drag.current = null;
    delete document.documentElement.dataset.columnResizing;
  };
  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const step = event.shiftKey ? BIG_STEP : STEP;
    const keys: Record<string, number> = {
      ArrowRight: column.width + step * direction,
      ArrowLeft: column.width - step * direction,
      Home: column.min,
      End: column.max,
      Enter: column.defaultWidth,
    };
    const next = keys[event.key];
    if (next === undefined) return;
    event.preventDefault();
    column.setWidth(next);
  };

  // Separador focável com valor é o "window splitter" do ARIA: um controle, embora o lint o trate
  // como elemento só de leitura.
  /* eslint-disable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex */
  return (
    <div
      role="separator"
      aria-orientation="vertical"
      aria-label={label}
      aria-valuenow={column.width}
      aria-valuemin={column.min}
      aria-valuemax={column.max}
      tabIndex={0}
      title="Arraste para ajustar; duplo clique volta ao tamanho original"
      onPointerDown={onPointerDown}
      onPointerMove={onPointerMove}
      onPointerUp={stop}
      onPointerCancel={stop}
      onLostPointerCapture={stop}
      onDoubleClick={() => column.setWidth(column.defaultWidth)}
      onKeyDown={onKeyDown}
      className={cn(
        "group/resize absolute inset-y-0 z-10 w-2 cursor-col-resize touch-none outline-none select-none pointer-coarse:w-4",
        edge === "end" ? "-right-1 pointer-coarse:-right-2" : "-left-1 pointer-coarse:-left-2",
        className,
      )}
    >
      <span
        aria-hidden
        className="absolute inset-y-0 left-1/2 w-0.5 -translate-x-1/2 bg-transparent transition-colors group-hover/resize:bg-primary/40 group-focus-visible/resize:bg-primary group-active/resize:bg-primary"
      />
    </div>
  );
  /* eslint-enable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex */
}
