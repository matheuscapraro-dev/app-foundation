// Andar pelas barras com o teclado: ← → dentro da linha, ↑ ↓ para a barra mais próxima na linha de
// cima ou de baixo que tenha barras. Código puro.
import type { GanttBar, GanttRow } from "@foundation/ui/lib/gantt-types";
import { dayNumber } from "@foundation/ui/lib/gantt-scale";

export type BarLocation = { bar: GanttBar; row: GanttRow; rowIndex: number };

export function indexBars(rows: GanttRow[]): Map<string, BarLocation> {
  const map = new Map<string, BarLocation>();
  rows.forEach((row, rowIndex) => {
    for (const bar of row.bars ?? []) map.set(bar.id, { bar, row, rowIndex });
  });
  return map;
}

const byStart = (a: GanttBar, b: GanttBar) => dayNumber(a.start) - dayNumber(b.start);

/** A primeira barra de todas (onde o Tab entra). */
export function firstBarId(rows: GanttRow[]): string | null {
  for (const row of rows) {
    const bars = [...(row.bars ?? [])].sort(byStart);
    if (bars[0]) return bars[0].id;
  }
  return null;
}

export function neighborBarId(
  rows: GanttRow[],
  location: BarLocation,
  direction: "left" | "right" | "up" | "down",
): string | null {
  if (direction === "left" || direction === "right") {
    const bars = [...(location.row.bars ?? [])].sort(byStart);
    const index = bars.findIndex((bar) => bar.id === location.bar.id);
    return bars[index + (direction === "right" ? 1 : -1)]?.id ?? null;
  }
  const step = direction === "down" ? 1 : -1;
  const middle = (dayNumber(location.bar.start) + dayNumber(location.bar.end)) / 2;
  for (let i = location.rowIndex + step; i >= 0 && i < rows.length; i += step) {
    const bars = rows[i]!.bars ?? [];
    if (!bars.length) continue;
    const closest = bars.reduce(
      (best, bar) => {
        const distance = Math.abs((dayNumber(bar.start) + dayNumber(bar.end)) / 2 - middle);
        return distance < best.distance ? { bar, distance } : best;
      },
      { bar: bars[0]!, distance: Number.POSITIVE_INFINITY },
    );
    return closest.bar.id;
  }
  return null;
}
