// Uma linha do Gantt: o nome fixo à esquerda e, na linha do tempo, o resumo, as barras, os marcos e o
// tique do dia prometido. Durante uma edição, desenha as barras na posição da prévia.
import { ChevronRight } from "lucide-react";
import type { PointerEvent as ReactPointerEvent } from "react";
import { GanttBarView, GanttMilestoneView, GanttSummaryBar } from "@foundation/ui/composed/gantt-bar";
import type { GanttBar, GanttDensity, GanttPreview, GanttRow } from "@foundation/ui/lib/gantt-types";
import {
  BAR_HEIGHT,
  LANE_HEIGHT,
  MILESTONE_TRACK,
  ROW_HEIGHT,
  assignLanes,
  clusterMilestones,
  fitLabel,
  mergeNearbyClusters,
} from "@foundation/ui/lib/gantt-layout";
import { dayNumber, type GanttScale } from "@foundation/ui/lib/gantt-scale";
import { cn } from "@foundation/ui/lib/utils";

/** Distância mínima entre dois losangos em cada zoom; mais perto que isso, viram um só com contador. */
const MILESTONE_GAP = { day: 12, week: 16, month: 30 } as const;

export type GanttRowViewProps = {
  row: GanttRow;
  index: number;
  top: number;
  height: number;
  scale: GanttScale;
  leftWidth: number;
  density: GanttDensity;
  today: string;
  preview: GanttPreview | null;
  movingIds: readonly string[];
  selectedBarIds: readonly string[];
  focusedBarId: string | null;
  /** Dá para arrastar e esticar as barras (quem só vê não tem as alças nem o cursor de pegar). */
  editable: boolean;
  /** Os marcos aparecem numa faixa embaixo das barras. */
  showMilestones: boolean;
  showBaseline: boolean;
  onToggle?: (rowId: string) => void;
  onBarPointerDown: (event: ReactPointerEvent<HTMLElement>, bar: GanttBar, rowId: string) => void;
  onBarPointerMove: (event: ReactPointerEvent<HTMLElement>) => void;
  onBarPointerUp: () => void;
  onBarFocus: (barId: string) => void;
};

export function GanttRowView(props: GanttRowViewProps) {
  const { row, top, height, scale, leftWidth, density, preview } = props;
  const depth = row.depth ?? 0;
  const bars = row.bars ?? [];
  const { items } = assignLanes(bars, preview?.bars);
  const barHeight = BAR_HEIGHT[density];
  const laneOffset = (ROW_HEIGHT[density] - barHeight) / 2;
  const centerY = ROW_HEIGHT[density] / 2;
  const todayNumber = dayNumber(props.today);
  const spanOf = (bar: GanttBar) => preview?.bars[bar.id] ?? bar;
  const sortedStarts = items.map(({ bar }) => scale.x(spanOf(bar).start)).sort((a, b) => a - b);

  return (
    <div
      role="row"
      aria-level={depth + 1}
      aria-expanded={row.hasChildren ? Boolean(row.expanded) : undefined}
      data-slot="gantt-row"
      className={cn(
        "group/row absolute left-0 flex border-b border-border/60",
        depth === 0 && row.hasChildren && "bg-muted/30",
      )}
      style={{ top, height, width: leftWidth + scale.width }}
    >
      <div
        role="rowheader"
        className="sticky left-0 z-10 flex shrink-0 items-center gap-1.5 border-r border-border bg-background pr-2 text-sm"
        style={{ width: leftWidth, paddingLeft: 8 + depth * 16 }}
      >
        {row.hasChildren ? (
          <button
            type="button"
            aria-label={row.expanded ? `Recolher ${row.textLabel}` : `Abrir ${row.textLabel}`}
            aria-expanded={Boolean(row.expanded)}
            onClick={() => props.onToggle?.(row.id)}
            className="flex size-5 shrink-0 items-center justify-center rounded-sm text-muted-foreground outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
          >
            <ChevronRight
              aria-hidden
              className={cn("size-4 transition-transform", row.expanded && "rotate-90")}
            />
          </button>
        ) : (
          <span aria-hidden className="w-5 shrink-0" />
        )}
        <span className={cn("min-w-0 flex-1 truncate", depth === 0 && "font-medium")}>{row.label}</span>
        {row.badge ? <span className="shrink-0">{row.badge}</span> : null}
      </div>
      <div role="gridcell" className="relative shrink-0" style={{ width: scale.width }}>
        {/* O prazo vem antes das barras: elas e os textos ficam por cima da linha, que não risca nada. */}
        {row.deadline ? (
          <div
            aria-hidden
            data-slot="gantt-deadline"
            className={cn(
              "pointer-events-none absolute w-0.5",
              bars.length > 0 ? "bg-destructive/45" : "bg-destructive",
            )}
            style={{ left: scale.xEnd(row.deadline) - 1, top: 6, height: height - 12 }}
          />
        ) : null}
        {row.summary ? (
          <GanttSummaryBar
            left={scale.x(row.summary.start)}
            width={scale.xEnd(row.summary.end) - scale.x(row.summary.start)}
            centerY={centerY}
            tone={row.summary.tone}
            label={row.summary.label}
            avoidX={row.deadline ? scale.xEnd(row.deadline) : undefined}
          />
        ) : null}
        {items.map(({ bar, lane }) => {
          const span = spanOf(bar);
          const left = scale.x(span.start);
          const width = scale.xEnd(span.end) - left;
          const moving = props.movingIds.includes(bar.id) || Boolean(preview?.bars[bar.id]);
          const nextStart = sortedStarts.find((x) => x > left) ?? scale.width;
          const icon = bar.state === "done" || bar.state === "late" || bar.state === "unassigned";
          const label = fitLabel(bar.label, bar.shortLabel, width, nextStart - (left + width), icon);
          const isActive = bar.state === "active" && dayNumber(span.start) <= todayNumber;
          return (
            <GanttBarView
              key={bar.id}
              bar={bar}
              left={left}
              width={width}
              top={laneOffset + lane * LANE_HEIGHT[density]}
              height={barHeight}
              elapsed={isActive ? scale.xEnd(props.today) - left : undefined}
              label={label ?? undefined}
              editable={props.editable}
              baseline={
                props.showBaseline && bar.baseline
                  ? {
                      left: scale.x(bar.baseline.start),
                      width: scale.xEnd(bar.baseline.end) - scale.x(bar.baseline.start),
                    }
                  : undefined
              }
              selected={props.selectedBarIds.includes(bar.id)}
              focused={props.focusedBarId === bar.id}
              moving={moving && Boolean(preview)}
              ghost={
                moving && preview?.bars[bar.id]
                  ? { left: scale.x(bar.start), width: scale.xEnd(bar.end) - scale.x(bar.start) }
                  : undefined
              }
              onPointerDown={(event) => props.onBarPointerDown(event, bar, row.id)}
              onPointerMove={props.onBarPointerMove}
              onPointerUp={props.onBarPointerUp}
              onFocus={() => props.onBarFocus(bar.id)}
            />
          );
        })}
        {(props.showMilestones || !row.bars?.length
          ? mergeNearbyClusters(
              clusterMilestones(row.milestones ?? [], preview?.milestones),
              scale.x,
              MILESTONE_GAP[scale.zoom],
            )
          : []
        ).map((cluster) => (
          <GanttMilestoneView
            key={cluster.date}
            cluster={cluster}
            x={scale.x(cluster.date) + (scale.xEnd(cluster.date) - scale.x(cluster.date)) / 2}
            centerY={row.bars?.length ? height - MILESTONE_TRACK[density] / 2 - 3 : centerY}
          />
        ))}
      </div>
      {/* A linha sob o mouse acende de ponta a ponta (nome e tempo), para o olho não se perder na largura. */}
      <div
        aria-hidden
        className="pointer-events-none absolute inset-0 z-[11] bg-foreground/[0.035] opacity-0 group-hover/row:opacity-100"
      />
    </div>
  );
}
