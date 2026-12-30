// A janela do Gantt: a escala (esticada até encher a largura), a rolagem e o que está à vista. Ao trocar
// o zoom, mantém o mesmo dia no meio; na primeira vez, põe hoje um pouco à esquerda. No zoom de mês, o
// intervalo inteiro se abre para caber na tela (é o "ver tudo"), em vez de sobrar tempo vazio à direita.
import { useEffect, useLayoutEffect, useRef, useState } from "react";
import type { GanttZoom } from "@foundation/ui/lib/gantt-types";
import { HEADER_HEIGHT, visibleRange } from "@foundation/ui/lib/gantt-layout";
import { DAY_WIDTH, addDays, createGanttScale, diffDays } from "@foundation/ui/lib/gantt-scale";

type Options = {
  from: string;
  to: string;
  today: string;
  zoom: GanttZoom;
  isWorkday: (iso: string) => boolean;
  compressNonWorkdays?: boolean;
  leftWidth: number;
  /** No zoom de dia, estreita os dias (até o mínimo legível) para o intervalo inteiro caber na tela. */
  fitRange?: boolean;
};

/** A menor largura de dia em que o número ainda se lê. */
const MIN_FIT_DAY = 22;

export function useGanttViewport({
  from,
  to,
  today,
  zoom,
  isWorkday,
  compressNonWorkdays,
  leftWidth,
  fitRange,
}: Options) {
  const scroller = useRef<HTMLDivElement>(null);
  const [viewport, setViewport] = useState({ top: 0, height: 800, width: 0 });
  const anchorDate = useRef<string | null>(null);

  // No mês, o dia cresce até o intervalo encher a tela (sem passar do tamanho do zoom de semana).
  const available = viewport.width - leftWidth;
  const fitDayWidth = () => {
    // Quantos "dias cheios" o intervalo ocupa: o fim de semana estreito conta só um pedaço.
    const units = createGanttScale({ from, to, zoom, isWorkday, compressNonWorkdays, dayWidth: 1 }).width;
    return Math.min(DAY_WIDTH.day, Math.max(MIN_FIT_DAY, Math.floor(available / units)));
  };
  const dayWidth =
    zoom === "month" && available > 0
      ? Math.min(DAY_WIDTH.week, Math.max(DAY_WIDTH.month, available / (diffDays(from, to) + 1)))
      : zoom === "day" && fitRange && available > 0
        ? fitDayWidth()
        : DAY_WIDTH[zoom];
  const requested = createGanttScale({ from, to, zoom, isWorkday, compressNonWorkdays, dayWidth });
  const missing = available - requested.width;
  const scale =
    missing > 1
      ? createGanttScale({
          from,
          to: addDays(to, Math.floor(missing / dayWidth)),
          zoom,
          isWorkday,
          compressNonWorkdays,
          dayWidth,
        })
      : requested;

  const read = (element: HTMLDivElement) => ({
    top: element.scrollTop,
    height: element.clientHeight || 800,
    width: element.clientWidth,
  });

  useLayoutEffect(() => {
    const element = scroller.current;
    if (!element) return;
    const visible = element.clientWidth - leftWidth;
    const target = anchorDate.current;
    element.scrollLeft = target ? scale.x(target) - visible / 2 : scale.x(today) - visible * 0.2;
  }, [zoom, from, to]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    const element = scroller.current;
    if (!element || typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(() => setViewport(read(element)));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  const onScroll = () => {
    const element = scroller.current;
    if (!element) return;
    anchorDate.current = scale.dateAt(element.scrollLeft + (element.clientWidth - leftWidth) / 2);
    const now = read(element);
    if (
      Math.abs(now.top - viewport.top) > 20 ||
      now.height !== viewport.height ||
      now.width !== viewport.width
    ) {
      setViewport(now);
    }
  };

  /** Só as linhas na janela (com folga) vão para a página. */
  const rowWindow = (tops: number[]) =>
    visibleRange(tops, Math.max(0, viewport.top - HEADER_HEIGHT), viewport.height);

  /** Rola o mínimo para a linha aparecer inteira. */
  const scrollToRow = (top: number | undefined, height: number) => {
    const element = scroller.current;
    if (!element || top === undefined) return;
    const visible = element.clientHeight - HEADER_HEIGHT;
    if (top < element.scrollTop) element.scrollTop = top;
    else if (top + height > element.scrollTop + visible) element.scrollTop = top + height - visible;
  };

  /** Rola na horizontal para o ponto aparecer (ou ficar a um terço, com `force`). */
  const scrollToX = (x: number, force = false) => {
    const element = scroller.current;
    if (!element) return;
    const visible = element.clientWidth - leftWidth;
    if (force) element.scrollLeft = x - visible * 0.2;
    else if (x < element.scrollLeft || x > element.scrollLeft + visible - 80)
      element.scrollLeft = x - visible / 3;
  };

  return { scroller, scale, onScroll, rowWindow, scrollToRow, scrollToX };
}
