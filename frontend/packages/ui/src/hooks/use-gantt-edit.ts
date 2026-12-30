// A mecânica de editar o Gantt: arrastar ou esticar com o ponteiro, ou empurrar um dia útil pelo
// teclado; pedir a prévia ao app a cada passo; e, ao soltar, confirmar ou cancelar. A regra de negócio
// (o que acontece com as outras barras) é do app, pela `onPreview`.
import { useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import type {
  GanttBar,
  GanttEditKind,
  GanttEditRequest,
  GanttPreview,
  GanttSpan,
} from "@foundation/ui/lib/gantt-types";
import { addDays, diffDays, dayNumber, stepWorkday, type GanttScale } from "@foundation/ui/lib/gantt-scale";

/** Quantos pixels o ponteiro anda antes de virar arrasto (abaixo disso é clique). */
const DRAG_THRESHOLD = 4;
/** A faixa da borda da barra que estica em vez de mover. */
export const RESIZE_HANDLE = 6;

export type GanttPending = {
  request: GanttEditRequest;
  preview: GanttPreview;
  phase: "editing" | "confirming";
  rowId: string;
};

type Options = {
  scale: GanttScale;
  barsById: Map<string, GanttBar>;
  selectedBarIds: readonly string[];
  isWorkday: (iso: string) => boolean;
  onPreview?: (request: GanttEditRequest) => GanttPreview | null;
  onCommit?: (request: GanttEditRequest, preview: GanttPreview) => void;
  /** Com confirmação, soltar abre o cartão de confirmar; sem ela, grava direto. */
  withConfirm: boolean;
  /** Clique sem arrasto; `additive` com Shift, Ctrl ou Cmd (somar à seleção). */
  onBarClick: (bar: GanttBar, additive: boolean) => void;
};

type DragState = {
  bar: GanttBar;
  rowId: string;
  /** Nulo quando a barra está travada: o ponteiro só seleciona. */
  kind: GanttEditKind | null;
  originX: number;
  startX: number;
  endX: number;
  moved: boolean;
  additive: boolean;
};

/** O tipo de edição pelo ponto onde a pessoa pegou a barra, respeitando o que está travado. */
export function editKindAt(offsetX: number, width: number, locked: GanttBar["locked"]): GanttEditKind | null {
  if (locked === "all") return null;
  if (offsetX >= width - RESIZE_HANDLE) return "resize-end";
  if (locked === "start") return null;
  if (offsetX <= RESIZE_HANDLE && width > RESIZE_HANDLE * 3) return "resize-start";
  return "move";
}

/** Sem `onPreview`, as barras pegas só mudam de lugar, sem efeito nas outras. */
export function defaultPreview(request: GanttEditRequest, barsById: Map<string, GanttBar>): GanttPreview {
  const anchor = barsById.get(request.barId);
  const bars: Record<string, GanttSpan> = {};
  if (!anchor) return { bars, message: "", tone: "ok" };
  if (request.kind !== "move") {
    bars[anchor.id] = { start: request.start, end: request.end };
    return { bars, message: "", tone: "ok" };
  }
  const delta = diffDays(anchor.start, request.start);
  for (const id of request.barIds) {
    const bar = barsById.get(id);
    if (bar) bars[id] = { start: addDays(bar.start, delta), end: addDays(bar.end, delta) };
  }
  return { bars, message: "", tone: "ok" };
}

export function useGanttEdit(options: Options) {
  const [pending, setPendingState] = useState<GanttPending | null>(null);
  const drag = useRef<DragState | null>(null);
  // O soltar pode chegar antes da tela redesenhar com a última prévia: a mais nova fica aqui também.
  const latest = useRef<GanttPending | null>(null);
  const setPending = (next: GanttPending | null) => {
    latest.current = next;
    setPendingState(next);
  };

  const propose = (rowId: string, request: GanttEditRequest) => {
    const preview = options.onPreview?.(request) ?? defaultPreview(request, options.barsById);
    setPending({ request, preview, phase: "editing", rowId });
  };

  const movingIds = (bar: GanttBar) =>
    options.selectedBarIds.includes(bar.id) ? [...options.selectedBarIds] : [bar.id];

  const finish = () => {
    const current = latest.current;
    if (!current) return;
    if (current.preview.blocked) {
      setPending(null);
      return;
    }
    if (options.withConfirm) setPending({ ...current, phase: "confirming" });
    else {
      options.onCommit?.(current.request, current.preview);
      setPending(null);
    }
  };

  const confirm = () => {
    const current = latest.current;
    if (!current || current.preview.blocked) return;
    options.onCommit?.(current.request, current.preview);
    setPending(null);
  };

  const cancel = () => setPending(null);

  const onPointerDown = (event: ReactPointerEvent<HTMLElement>, bar: GanttBar, rowId: string) => {
    if (event.button !== 0) return;
    const rect = event.currentTarget.getBoundingClientRect();
    const kind = editKindAt(event.clientX - rect.left, rect.width, bar.locked);
    drag.current = {
      bar,
      rowId,
      kind,
      originX: event.clientX,
      startX: options.scale.x(bar.start),
      endX: options.scale.xEnd(bar.end),
      moved: false,
      additive: event.shiftKey || event.ctrlKey || event.metaKey,
    };
    event.currentTarget.setPointerCapture?.(event.pointerId);
  };

  const onPointerMove = (event: ReactPointerEvent<HTMLElement>) => {
    const state = drag.current;
    if (!state?.kind) return;
    const dx = event.clientX - state.originX;
    if (!state.moved && Math.abs(dx) < DRAG_THRESHOLD) return;
    state.moved = true;
    const { bar, kind } = state;
    const scale = options.scale;
    let start = bar.start;
    let end = bar.end;
    if (kind === "move") {
      start = scale.dateAt(state.startX + dx + 1);
      end = addDays(bar.end, diffDays(bar.start, start));
    } else if (kind === "resize-end") {
      end = scale.dateAt(state.endX + dx - 1);
      if (dayNumber(end) < dayNumber(start)) end = start;
    } else {
      start = scale.dateAt(state.startX + dx + 1);
      if (dayNumber(start) > dayNumber(end)) start = end;
    }
    const last = latest.current;
    if (last && last.request.start === start && last.request.end === end) return;
    propose(state.rowId, {
      kind,
      barId: bar.id,
      barIds: kind === "move" ? movingIds(bar) : [bar.id],
      start,
      end,
    });
  };

  const onPointerUp = () => {
    const state = drag.current;
    drag.current = null;
    if (!state) return;
    if (!state.moved) {
      options.onBarClick(state.bar, state.additive);
      return;
    }
    finish();
  };

  /** Teclado: um dia útil por toque, somando ao que já foi proposto. */
  const nudge = (bar: GanttBar, rowId: string, kind: "move" | "resize-end", step: 1 | -1) => {
    if (bar.locked === "all" || (kind === "move" && bar.locked === "start")) return false;
    const last = latest.current;
    const current = last?.request.barId === bar.id ? last.request : { ...bar, kind, barId: bar.id };
    const start = kind === "move" ? stepWorkday(current.start, step, options.isWorkday) : current.start;
    const shift = diffDays(current.start, start);
    let end =
      kind === "move" ? addDays(current.end, shift) : stepWorkday(current.end, step, options.isWorkday);
    if (dayNumber(end) < dayNumber(start)) end = start;
    propose(rowId, { kind, barId: bar.id, barIds: kind === "move" ? movingIds(bar) : [bar.id], start, end });
    return true;
  };

  return { pending, onPointerDown, onPointerMove, onPointerUp, nudge, finish, confirm, cancel };
}
