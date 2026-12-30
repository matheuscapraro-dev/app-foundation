// Os gestos do mouse no Gantt, fora de editar barras: arrastar o fundo anda pela linha do tempo (como num
// mapa) e Ctrl (ou ⌘) + rodinha muda o zoom. No toque, o dedo já rola a tela e não passa por aqui.
import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent, type RefObject } from "react";
import type { GanttZoom } from "@foundation/ui/lib/gantt-types";

const ZOOMS: GanttZoom[] = ["month", "week", "day"];
/** Quanto o ponteiro anda antes de virar arrasto (abaixo disso é clique). */
const PAN_THRESHOLD = 4;
/** O tempo mínimo entre dois passos de zoom: um giro da rodinha dispara vários eventos. */
const ZOOM_PAUSE_MS = 350;
/** Onde o arrasto do fundo não começa: o que tem ação própria ou texto para selecionar. */
const NOT_BACKGROUND = "button, a, input, [role='rowheader'], [role='dialog'], [data-slot='gantt-milestone']";

type Options = {
  scroller: RefObject<HTMLDivElement | null>;
  zoom: GanttZoom;
  onZoomChange?: (zoom: GanttZoom) => void;
  /** Durante uma edição de barra, o fundo fica parado. */
  disabled: boolean;
};

export function useGanttGestures({ scroller, zoom, onZoomChange, disabled }: Options) {
  const [panning, setPanning] = useState(false);
  const pan = useRef<{ x: number; y: number; left: number; top: number; moved: boolean } | null>(null);

  // Ouvinte nativo: o `onWheel` do React é passivo e não consegue segurar o zoom da página.
  const latest = useRef({ zoom, onZoomChange, at: 0 });
  useEffect(() => {
    latest.current.zoom = zoom;
    latest.current.onZoomChange = onZoomChange;
  });
  useEffect(() => {
    const element = scroller.current;
    if (!element) return;
    const onWheel = (event: WheelEvent) => {
      const state = latest.current;
      if (!(event.ctrlKey || event.metaKey) || !state.onZoomChange) return;
      event.preventDefault();
      if (event.timeStamp - state.at < ZOOM_PAUSE_MS || event.deltaY === 0) return;
      const next = ZOOMS[ZOOMS.indexOf(state.zoom) + (event.deltaY < 0 ? 1 : -1)];
      if (!next) return;
      state.at = event.timeStamp;
      state.onZoomChange(next);
    };
    element.addEventListener("wheel", onWheel, { passive: false });
    return () => element.removeEventListener("wheel", onWheel);
  }, [scroller]);

  const onPointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    const element = scroller.current;
    if (!element || disabled || event.pointerType !== "mouse" || event.button !== 0) return;
    if ((event.target as HTMLElement).closest(NOT_BACKGROUND)) return;
    pan.current = {
      x: event.clientX,
      y: event.clientY,
      left: element.scrollLeft,
      top: element.scrollTop,
      moved: false,
    };
    event.currentTarget.setPointerCapture?.(event.pointerId);
  };

  const onPointerMove = (event: ReactPointerEvent<HTMLDivElement>) => {
    const state = pan.current;
    const element = scroller.current;
    if (!state || !element) return;
    const dx = event.clientX - state.x;
    const dy = event.clientY - state.y;
    if (!state.moved) {
      if (Math.abs(dx) + Math.abs(dy) < PAN_THRESHOLD) return;
      state.moved = true;
      setPanning(true);
    }
    element.scrollTo(state.left - dx, state.top - dy);
  };

  const onPointerEnd = () => {
    if (pan.current?.moved) setPanning(false);
    pan.current = null;
  };

  return {
    panning,
    handlers: { onPointerDown, onPointerMove, onPointerUp: onPointerEnd, onPointerCancel: onPointerEnd },
  };
}
