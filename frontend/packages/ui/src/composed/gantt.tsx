// Gantt de linha do tempo: uma linha por item, várias barras e marcos na mesma linha, cabeçalho do
// tempo fixo, coluna de nomes fixa e linhas virtualizadas. A regra de negócio fica com o app: ele
// responde a prévia de cada edição (`onPreview`), grava (`onCommit`) e desenha a confirmação.
//
// Teclado: ↑ ↓ ← → andam pelas barras; Enter abre (`onBarActivate`); Alt+← → movem um dia útil e
// Shift+Alt+← → mudam o fim, com prévia; Enter confirma e Esc cancela; + e − mudam o zoom; T vai a hoje.
// Mouse: arrastar o fundo anda pela linha do tempo; Ctrl (ou ⌘) + rodinha muda o zoom; o botão Hoje volta a hoje.
import { useEffect, useRef, useState, type CSSProperties, type KeyboardEvent } from "react";
import { ColumnResizeHandle } from "@foundation/ui/composed/column-resize-handle";
import { GanttEditOverlay, GanttPlaceholder } from "@foundation/ui/composed/gantt-overlay";
import { GanttBackdrop, GanttHeader, GanttOffDayVeil } from "@foundation/ui/composed/gantt-header";
import type { GanttProps } from "@foundation/ui/composed/gantt-props";
import { GanttRowView } from "@foundation/ui/composed/gantt-row";
import { useColumnWidth } from "@foundation/ui/hooks/use-column-width";
import { useGanttEdit } from "@foundation/ui/hooks/use-gantt-edit";
import { useGanttGestures } from "@foundation/ui/hooks/use-gantt-gestures";
import { useGanttViewport } from "@foundation/ui/hooks/use-gantt-viewport";
import type { GanttBar, GanttRow, GanttZoom } from "@foundation/ui/lib/gantt-types";
import { HEADER_HEIGHT, assignLanes, rowHeight } from "@foundation/ui/lib/gantt-layout";
import { firstBarId, indexBars, neighborBarId } from "@foundation/ui/lib/gantt-nav";
import { isWeekday } from "@foundation/ui/lib/gantt-scale";
import { cn } from "@foundation/ui/lib/utils";

const ZOOMS: GanttZoom[] = ["month", "week", "day"];

export type { GanttProps };

export function Gantt(props: GanttProps) {
  const { rows, today, zoom, label } = props;
  const density = props.density ?? "comfortable";
  const isWorkday = props.isWorkday ?? isWeekday;
  const column = useColumnWidth({
    storageKey: props.columnStorageKey ?? "gantt-column",
    defaultWidth: 240,
    min: 160,
    max: 420,
  });
  const leftWidth = column.width;
  const { scroller, scale, onScroll, rowWindow, scrollToRow, scrollToX } = useGanttViewport({
    from: props.from,
    to: props.to,
    today,
    zoom,
    isWorkday,
    compressNonWorkdays: props.compressNonWorkdays,
    leftWidth,
    fitRange: props.fitRange,
  });
  const [internalSelection, setInternalSelection] = useState<string[]>([]);
  const selected = props.selectedBarIds ?? internalSelection;
  const setSelected = (ids: string[]) => (props.onSelectionChange ?? setInternalSelection)(ids);
  const [focusedBarId, setFocusedBarId] = useState<string | null>(null);
  const pendingFocus = useRef<string | null>(null);

  // Sem prévia nem gravação, ninguém edita: as barras só abrem (nada de arrastar e ver voltar).
  const editable = Boolean(props.onPreview ?? props.onCommit);
  const asGrabbed = (bar: GanttBar): GanttBar => (editable ? bar : { ...bar, locked: "all" });

  const locations = indexBars(rows);
  const barsById = new Map([...locations.values()].map((l) => [l.bar.id, l.bar]));
  const edit = useGanttEdit({
    scale,
    barsById,
    selectedBarIds: selected,
    isWorkday,
    onPreview: props.onPreview,
    onCommit: props.onCommit,
    withConfirm: Boolean(props.renderConfirm),
    onBarClick: (bar, additive) => {
      setFocusedBarId(bar.id);
      if (additive)
        setSelected(
          selected.includes(bar.id) ? selected.filter((id) => id !== bar.id) : [...selected, bar.id],
        );
      else {
        setSelected([bar.id]);
        props.onBarActivate?.(bar.id);
      }
    },
  });
  const preview = edit.pending?.preview ?? null;
  const showMilestones = props.showMilestones ?? true;
  const withMilestones = (row: GanttRow) =>
    showMilestones && Boolean(row.milestones?.length) && Boolean(row.bars?.length);
  const heights = rows.map((row) =>
    rowHeight(density, assignLanes(row.bars ?? [], preview?.bars).lanes, withMilestones(row)),
  );
  const tops = heights.reduce<number[]>((acc, h, i) => [...acc, (acc[i] ?? 0) + h], [0]);

  const [first, last] = rowWindow(tops);

  const reveal = (barId: string, focus: boolean) => {
    const location = locations.get(barId);
    if (!location) return;
    scrollToRow(tops[location.rowIndex], heights[location.rowIndex] ?? 40);
    scrollToX(scale.x(location.bar.start));
    setFocusedBarId(barId);
    if (focus) pendingFocus.current = barId;
  };

  // Quem usa pede "mostre esta barra" (busca, link direto): a barra vira a do teclado e a tela rola até ela.
  const [revealed, setRevealed] = useState<string | null | undefined>(undefined);
  if (props.revealBarId !== revealed) {
    setRevealed(props.revealBarId);
    if (props.revealBarId && locations.has(props.revealBarId)) setFocusedBarId(props.revealBarId);
  }
  useEffect(() => {
    const location = props.revealBarId ? locations.get(props.revealBarId) : undefined;
    if (!location) return;
    scrollToRow(tops[location.rowIndex], heights[location.rowIndex] ?? 40);
    scrollToX(scale.x(location.bar.start));
  }, [props.revealBarId]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    const id = pendingFocus.current;
    if (!id) return;
    const element = scroller.current?.querySelector<HTMLElement>(`[data-bar-id="${CSS.escape(id)}"]`);
    if (element) {
      element.focus({ preventScroll: true });
      pendingFocus.current = null;
    }
  });

  const gestures = useGanttGestures({
    scroller,
    zoom,
    onZoomChange: props.onZoomChange,
    disabled: Boolean(edit.pending),
  });

  // Na captura: a dica da barra também ouve o Esc e o engoliria antes de chegar aqui.
  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const target = event.target as HTMLElement;
    if (target.closest("input, textarea, select, [contenteditable='true']")) return;
    if (event.key === "Escape" && edit.pending) {
      event.preventDefault();
      edit.cancel();
      return;
    }
    if (event.key === "+" || event.key === "-") {
      const next = ZOOMS[ZOOMS.indexOf(zoom) + (event.key === "+" ? 1 : -1)];
      if (next && props.onZoomChange) {
        event.preventDefault();
        props.onZoomChange(next);
      }
      return;
    }
    if (event.key.toLowerCase() === "t" && !event.altKey && !event.ctrlKey && !event.metaKey) {
      scrollToX(scale.x(today), true);
      return;
    }
    const barId = target.dataset.barId;
    const location = barId ? locations.get(barId) : undefined;
    if (!location) return;
    const arrows: Record<string, "left" | "right" | "up" | "down"> = {
      ArrowLeft: "left",
      ArrowRight: "right",
      ArrowUp: "up",
      ArrowDown: "down",
    };
    const direction = arrows[event.key];
    if (direction && event.altKey && (direction === "left" || direction === "right")) {
      event.preventDefault();
      edit.nudge(
        asGrabbed(location.bar),
        location.row.id,
        event.shiftKey ? "resize-end" : "move",
        direction === "right" ? 1 : -1,
      );
    } else if (direction && !edit.pending) {
      event.preventDefault();
      const next = neighborBarId(rows, location, direction);
      if (next) reveal(next, true);
    } else if (event.key === "Enter") {
      event.preventDefault();
      if (edit.pending?.phase === "editing") edit.finish();
      else if (!edit.pending) {
        setSelected([location.bar.id]);
        props.onBarActivate?.(location.bar.id);
      }
    } else if (event.key === " ") {
      event.preventDefault();
      setSelected(
        selected.includes(location.bar.id)
          ? selected.filter((id) => id !== location.bar.id)
          : [...selected, location.bar.id],
      );
    }
  };

  const pendingRowIndex = edit.pending ? rows.findIndex((row) => row.id === edit.pending!.rowId) : -1;
  const pendingSpan = edit.pending
    ? (preview?.bars[edit.pending.request.barId] ?? edit.pending.request)
    : null;
  const tabStop = focusedBarId && locations.has(focusedBarId) ? focusedBarId : firstBarId(rows);
  // A linha com o foco do teclado e a que está sendo editada ficam sempre na página, mesmo fora da janela.
  const pinnedRows = [tabStop ? locations.get(tabStop)?.rowIndex : undefined, pendingRowIndex].filter(
    (i): i is number => i !== undefined && i >= 0 && (i < first || i >= last),
  );
  const renderedRows = [...pinnedRows, ...Array.from({ length: last - first }, (_, i) => first + i)];

  return (
    <div
      ref={scroller}
      role="treegrid"
      aria-label={label}
      aria-rowcount={rows.length}
      data-slot="gantt"
      onScroll={onScroll}
      onKeyDownCapture={onKeyDown}
      className={cn(
        "relative overflow-auto overscroll-contain rounded-lg border border-border bg-background",
        props.className,
      )}
      // A largura da coluna de nomes, para o texto das barras grudar na beira dela ao rolar.
      style={
        {
          "--gantt-left": `${leftWidth}px`,
          height: props.maxHeight
            ? Math.min(props.maxHeight, HEADER_HEIGHT + Math.max(tops.at(-1) ?? 0, 80) + 20)
            : undefined,
        } as CSSProperties
      }
    >
      <GanttHeader
        scale={scale}
        leftWidth={leftWidth}
        today={today}
        corner={props.corner}
        resizeHandle={<ColumnResizeHandle column={column} label="Largura da coluna de nomes" />}
        onToday={() => scrollToX(scale.x(today), true)}
        deadline={props.deadline}
      />
      <div
        className={cn("relative", gestures.panning && "cursor-grabbing select-none")}
        {...gestures.handlers}
        style={{
          height: props.loading ? 6 * 40 : Math.max(tops.at(-1) ?? 0, 80),
          width: leftWidth + scale.width,
        }}
      >
        <GanttBackdrop scale={scale} leftWidth={leftWidth} today={today} deadline={props.deadline?.date} />
        {props.loading || rows.length === 0 ? (
          <GanttPlaceholder
            loading={Boolean(props.loading)}
            width={Math.min(leftWidth + 480, leftWidth + scale.width)}
            empty={props.empty}
          />
        ) : (
          renderedRows.map((index) => {
            const row = rows[index]!;
            return (
              <GanttRowView
                key={row.id}
                row={row}
                index={index}
                top={tops[index] ?? 0}
                height={heights[index] ?? 40}
                scale={scale}
                leftWidth={leftWidth}
                density={density}
                today={today}
                preview={preview}
                movingIds={edit.pending?.request.barIds ?? []}
                selectedBarIds={selected}
                focusedBarId={tabStop}
                editable={editable}
                showMilestones={withMilestones(row)}
                showBaseline={props.showBaseline ?? true}
                onToggle={props.onToggleRow}
                onBarPointerDown={(event, bar, rowId) => edit.onPointerDown(event, asGrabbed(bar), rowId)}
                onBarPointerMove={edit.onPointerMove}
                onBarPointerUp={edit.onPointerUp}
                onBarFocus={setFocusedBarId}
              />
            );
          })
        )}
        {props.loading || rows.length === 0 ? null : <GanttOffDayVeil scale={scale} leftWidth={leftWidth} />}
        {edit.pending && pendingSpan && pendingRowIndex >= 0 ? (
          <GanttEditOverlay
            left={leftWidth + scale.x(pendingSpan.start)}
            rowTop={tops[pendingRowIndex] ?? 0}
            rowHeight={heights[pendingRowIndex] ?? 40}
            message={edit.pending.preview.message}
            tone={edit.pending.preview.tone}
            blocked={edit.pending.preview.blocked}
            confirmLabel="Confirmar a mudança"
            confirm={
              edit.pending.phase === "confirming" && props.renderConfirm
                ? props.renderConfirm({
                    request: edit.pending.request,
                    preview: edit.pending.preview,
                    confirm: edit.confirm,
                    cancel: edit.cancel,
                  })
                : undefined
            }
          />
        ) : null}
      </div>
      <div aria-live="polite" className="sr-only">
        {edit.pending ? (edit.pending.preview.blocked ?? edit.pending.preview.message) : ""}
      </div>
    </div>
  );
}
