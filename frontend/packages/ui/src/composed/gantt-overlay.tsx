// O que flutua sobre o Gantt durante uma edição: o chip com o efeito ("Entrega 24/11 → 28/11") e, ao
// soltar, o cartão de confirmar que o app desenha.
import type { ReactNode } from "react";
import type { GanttPreviewTone } from "@foundation/ui/lib/gantt-types";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { cn } from "@foundation/ui/lib/utils";

const TONES: Record<GanttPreviewTone, string> = {
  ok: "border-success/60",
  warning: "border-warning",
  danger: "border-destructive",
};

type OverlayProps = {
  left: number;
  rowTop: number;
  rowHeight: number;
  message: string;
  tone: GanttPreviewTone;
  blocked?: string;
  /** O cartão de confirmar (só depois de soltar). */
  confirm?: ReactNode;
  confirmLabel: string;
};

export function GanttEditOverlay({
  left,
  rowTop,
  rowHeight,
  message,
  tone,
  blocked,
  confirm,
  confirmLabel,
}: OverlayProps) {
  // Depois de soltar, o cartão de confirmar já diz o efeito: o chip sai para não repetir.
  const text = confirm ? "" : (blocked ?? message);
  const chipTop = rowTop >= 40 ? rowTop - 36 : rowTop + rowHeight + 4;
  return (
    <>
      {text ? (
        <div
          data-slot="gantt-preview-chip"
          className={cn(
            "pointer-events-none absolute z-30 max-w-80 truncate rounded-lg border-2 bg-popover px-3 py-1.5 text-xs font-semibold text-popover-foreground shadow-md",
            blocked ? TONES.danger : TONES[tone],
          )}
          style={{ left: Math.max(left, 4), top: chipTop }}
        >
          {text}
        </div>
      ) : null}
      {confirm ? (
        <div
          role="dialog"
          aria-label={confirmLabel}
          data-slot="gantt-confirm"
          className="absolute z-40 w-72 rounded-xl border border-border bg-popover p-3 text-popover-foreground shadow-lg"
          style={{ left: Math.max(left, 4), top: rowTop + rowHeight + 4 }}
        >
          {confirm}
        </div>
      ) : null}
    </>
  );
}

/** O que aparece no lugar das linhas: os traços de carregando ou o texto de "nada aqui". */
export function GanttPlaceholder({
  loading,
  width,
  empty,
}: {
  loading: boolean;
  width: number;
  empty: ReactNode;
}) {
  return loading ? (
    <div className="sticky left-0 grid gap-3 p-3" style={{ width }}>
      {Array.from({ length: 5 }, (_, i) => (
        <Skeleton key={i} className="h-6 w-full" />
      ))}
    </div>
  ) : (
    <div
      className="sticky left-0 flex min-h-20 items-center p-4 text-sm text-muted-foreground"
      style={{ width: "min(100%, 40rem)" }}
    >
      {empty}
    </div>
  );
}
