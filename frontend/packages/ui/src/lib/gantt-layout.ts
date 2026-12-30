// Disposição das barras numa linha: subfaixas quando duas se sobrepõem, marcos do mesmo dia num só
// losango com contador e onde cabe o rótulo. Código puro, testado à parte.
import type { GanttBar, GanttDensity, GanttMilestone, GanttSpan } from "@foundation/ui/lib/gantt-types";
import { dayNumber } from "@foundation/ui/lib/gantt-scale";

/** Altura do cabeçalho do tempo (dois andares de 24 px). */
export const HEADER_HEIGHT = 48;

/** Altura de uma linha com uma faixa só. */
export const ROW_HEIGHT: Record<GanttDensity, number> = { comfortable: 40, compact: 28 };
/** Quanto cada faixa a mais acrescenta. */
export const LANE_HEIGHT: Record<GanttDensity, number> = { comfortable: 26, compact: 20 };
/** Altura da barra. */
export const BAR_HEIGHT: Record<GanttDensity, number> = { comfortable: 22, compact: 16 };

export type LaidOutBar = { bar: GanttBar; lane: number };

/**
 * Põe cada barra na primeira faixa onde ela não encosta em outra. A ordem de entrada é mantida
 * entre as que começam no mesmo dia, para a sequência do roteiro ficar estável.
 */
export function assignLanes(
  bars: GanttBar[],
  spans?: Record<string, GanttSpan>,
): { items: LaidOutBar[]; lanes: number } {
  const spanOf = (bar: GanttBar) => spans?.[bar.id] ?? bar;
  const order = bars
    .map((bar, index) => ({ bar, index }))
    .sort((a, b) => dayNumber(spanOf(a.bar).start) - dayNumber(spanOf(b.bar).start) || a.index - b.index);
  const laneEnds: number[] = [];
  const items: LaidOutBar[] = [];
  for (const { bar } of order) {
    const span = spanOf(bar);
    const start = dayNumber(span.start);
    let lane = laneEnds.findIndex((end) => end < start);
    if (lane === -1) {
      lane = laneEnds.length;
      laneEnds.push(0);
    }
    laneEnds[lane] = dayNumber(span.end);
    items.push({ bar, lane });
  }
  return { items, lanes: Math.max(1, laneEnds.length) };
}

/** A faixa dos marcos, embaixo das barras: o marco nunca fica por cima do texto da barra. */
export const MILESTONE_TRACK: Record<GanttDensity, number> = { comfortable: 14, compact: 12 };

export function rowHeight(density: GanttDensity, lanes: number, withMilestones = false): number {
  return (
    ROW_HEIGHT[density] +
    (Math.max(1, lanes) - 1) * LANE_HEIGHT[density] +
    (withMilestones ? MILESTONE_TRACK[density] : 0)
  );
}

export type MilestoneCluster = {
  date: string;
  items: GanttMilestone[];
  /** O estado que manda no desenho: vencido > pendente > feito. */
  state: "pending" | "done" | "overdue";
};

/** Junta os marcos do mesmo dia; o estado do grupo é o mais urgente entre eles. */
export function clusterMilestones(
  milestones: GanttMilestone[],
  dates?: Record<string, string>,
): MilestoneCluster[] {
  const byDate = new Map<string, GanttMilestone[]>();
  for (const milestone of milestones) {
    const date = dates?.[milestone.id] ?? milestone.date;
    byDate.set(date, [...(byDate.get(date) ?? []), milestone]);
  }
  return [...byDate.entries()]
    .sort(([a], [b]) => dayNumber(a) - dayNumber(b))
    .map(([date, items]) => ({
      date,
      items,
      state: items.some((m) => m.state === "overdue")
        ? "overdue"
        : items.some((m) => (m.state ?? "pending") === "pending")
          ? "pending"
          : "done",
    }));
}

/**
 * No zoom afastado, marcos de dias vizinhos se sobrepõem: os que ficam a menos de `gap` pixels do
 * anterior entram no mesmo losango (com contador), e o estado continua sendo o mais urgente.
 */
export function mergeNearbyClusters(
  clusters: MilestoneCluster[],
  xOf: (date: string) => number,
  gap = 12,
): MilestoneCluster[] {
  const rank = { overdue: 2, pending: 1, done: 0 } as const;
  const merged: MilestoneCluster[] = [];
  for (const cluster of clusters) {
    const last = merged.at(-1);
    if (last && xOf(cluster.date) - xOf(last.date) < gap) {
      last.items = [...last.items, ...cluster.items];
      if (rank[cluster.state] > rank[last.state]) last.state = cluster.state;
    } else {
      merged.push({ ...cluster, items: [...cluster.items] });
    }
  }
  return merged;
}

/** Largura aproximada de um texto em `text-xs` (12 px), com a folga dos lados e do ícone. */
export function estimateLabelWidth(label: string, withIcon: boolean): number {
  return Math.ceil(label.length * 6.6) + 16 + (withIcon ? 16 : 0);
}

export type LabelPlacement = "inside" | "after" | "none";

/** Dentro da barra se cabe; senão depois dela, se houver espaço até a próxima; senão só na dica. */
export function placeLabel(
  label: string | undefined,
  barWidth: number,
  roomAfter: number,
  withIcon: boolean,
): LabelPlacement {
  if (!label) return "none";
  const needed = estimateLabelWidth(label, withIcon);
  if (needed <= barWidth) return "inside";
  if (needed - 8 <= roomAfter) return "after";
  return "none";
}

export type FittedLabel = { text: string; placement: "inside" | "after" };

/** A menor barra que ainda leva texto dentro (umas quatro letras e as reticências). */
const MIN_INSIDE_WIDTH = 44;

/**
 * O texto que a barra mostra, sempre que der: o completo dentro; senão o completo depois dela (se há espaço até a
 * próxima); senão o curto dentro; senão o curto cortado com reticências. Só a barra muito estreita fica sem texto
 * (a dica ao passar o mouse continua dizendo tudo).
 */
export function fitLabel(
  label: string | undefined,
  shortLabel: string | undefined,
  barWidth: number,
  roomAfter: number,
  withIcon: boolean,
): FittedLabel | null {
  if (!label) return null;
  if (estimateLabelWidth(label, withIcon) <= barWidth) return { text: label, placement: "inside" };
  if (estimateLabelWidth(label, false) - 8 <= roomAfter) return { text: label, placement: "after" };
  if (barWidth >= MIN_INSIDE_WIDTH + (withIcon ? 16 : 0))
    return { text: shortLabel ?? label, placement: "inside" };
  return null;
}

/** As linhas que aparecem na janela (com uma folga em cima e embaixo), pela posição de cada uma. */
export function visibleRange(
  tops: number[],
  scrollTop: number,
  viewport: number,
  overscan = 6,
): [number, number] {
  const count = tops.length - 1;
  if (count <= 0) return [0, 0];
  let first = 0;
  while (first < count - 1 && tops[first + 1]! <= scrollTop) first++;
  let last = first;
  while (last < count - 1 && tops[last]! < scrollTop + viewport) last++;
  return [Math.max(0, first - overscan), Math.min(count, last + overscan + 1)];
}
