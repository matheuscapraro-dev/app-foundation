// As peças desenhadas numa linha do Gantt: a barra (com o estado em forma e ícone, não só em cor),
// o marco em losango e a barra fina de resumo.
import { CircleAlert, CircleHelp, Check, Pin } from "lucide-react";
import type { PointerEvent as ReactPointerEvent } from "react";
import type { GanttBar, GanttSummaryTone } from "@foundation/ui/lib/gantt-types";
import type { MilestoneCluster as MilestoneClusterLike } from "@foundation/ui/lib/gantt-layout";
import type { PaletteColorName } from "@foundation/ui/lib/palette";
import { Tooltip, TooltipContent, TooltipTrigger } from "@foundation/ui/components/tooltip";
import { cn } from "@foundation/ui/lib/utils";

// Classes escritas por inteiro: o Tailwind só gera o que encontra no código.
const BAR_COLORS: Record<PaletteColorName, { soft: string; border: string; fill: string; elapsed: string }> =
  {
    Gray: {
      soft: "bg-tag-gray-soft",
      border: "border-tag-gray",
      fill: "bg-tag-gray/55",
      elapsed: "bg-tag-gray/30",
    },
    Red: {
      soft: "bg-tag-red-soft",
      border: "border-tag-red",
      fill: "bg-tag-red/55",
      elapsed: "bg-tag-red/30",
    },
    Orange: {
      soft: "bg-tag-orange-soft",
      border: "border-tag-orange",
      fill: "bg-tag-orange/55",
      elapsed: "bg-tag-orange/30",
    },
    Amber: {
      soft: "bg-tag-amber-soft",
      border: "border-tag-amber",
      fill: "bg-tag-amber/55",
      elapsed: "bg-tag-amber/30",
    },
    Green: {
      soft: "bg-tag-green-soft",
      border: "border-tag-green",
      fill: "bg-tag-green/55",
      elapsed: "bg-tag-green/30",
    },
    Teal: {
      soft: "bg-tag-teal-soft",
      border: "border-tag-teal",
      fill: "bg-tag-teal/55",
      elapsed: "bg-tag-teal/30",
    },
    Sky: {
      soft: "bg-tag-sky-soft",
      border: "border-tag-sky",
      fill: "bg-tag-sky/55",
      elapsed: "bg-tag-sky/30",
    },
    Blue: {
      soft: "bg-tag-blue-soft",
      border: "border-tag-blue",
      fill: "bg-tag-blue/55",
      elapsed: "bg-tag-blue/30",
    },
    Violet: {
      soft: "bg-tag-violet-soft",
      border: "border-tag-violet",
      fill: "bg-tag-violet/55",
      elapsed: "bg-tag-violet/30",
    },
    Pink: {
      soft: "bg-tag-pink-soft",
      border: "border-tag-pink",
      fill: "bg-tag-pink/55",
      elapsed: "bg-tag-pink/30",
    },
  };

type BarViewProps = {
  bar: GanttBar;
  left: number;
  width: number;
  top: number;
  height: number;
  /** Até onde a barra em andamento já foi vivida (px desde o início da barra). */
  elapsed?: number;
  label?: { text: string; placement: "inside" | "after" };
  baseline?: { left: number; width: number };
  selected: boolean;
  focused: boolean;
  /** A barra está sendo movida: desenha a sombra translúcida. */
  moving?: boolean;
  /** Onde a barra estava antes do arrasto (contorno tracejado). */
  ghost?: { left: number; width: number };
  /** Dá para arrastar e esticar: mostra as alças nas pontas ao passar o mouse. */
  editable: boolean;
  onPointerDown: (event: ReactPointerEvent<HTMLButtonElement>) => void;
  onPointerMove: (event: ReactPointerEvent<HTMLButtonElement>) => void;
  onPointerUp: (event: ReactPointerEvent<HTMLButtonElement>) => void;
  onFocus: () => void;
};

export function GanttBarView(props: BarViewProps) {
  const { bar, left, width, top, height, elapsed, label, baseline, selected, focused, moving, ghost } = props;
  const draggable = props.editable && bar.locked !== "all";
  const colors = BAR_COLORS[bar.color] ?? BAR_COLORS.Gray;
  const state = bar.state ?? "planned";
  const icon =
    state === "done" ? (
      <Check aria-hidden className="size-3 shrink-0" />
    ) : state === "late" ? (
      <CircleAlert aria-hidden className="size-3 shrink-0 text-destructive" />
    ) : state === "unassigned" ? (
      <CircleHelp aria-hidden className="size-3 shrink-0 text-muted-foreground" />
    ) : null;

  return (
    <>
      {ghost ? (
        <div
          aria-hidden
          className="pointer-events-none absolute rounded-md border border-dashed border-muted-foreground/60"
          style={{ left: ghost.left, width: Math.max(ghost.width, 4), top, height }}
        />
      ) : null}
      {baseline ? (
        <div
          aria-hidden
          data-slot="gantt-baseline"
          className="pointer-events-none absolute h-0.5 rounded-full bg-muted-foreground/50"
          style={{ left: baseline.left, width: Math.max(baseline.width, 2), top: top + height + 2 }}
        />
      ) : null}
      <Tooltip>
        <TooltipTrigger
          render={
            <button
              type="button"
              data-slot="gantt-bar"
              data-bar-id={bar.id}
              data-state={state}
              aria-label={bar.description}
              aria-pressed={selected}
              tabIndex={focused ? 0 : -1}
              onPointerDown={props.onPointerDown}
              onPointerMove={props.onPointerMove}
              onPointerUp={props.onPointerUp}
              onFocus={props.onFocus}
              className={cn(
                // `overflow-clip` (e não `hidden`) corta o texto sem virar área de rolagem: o rótulo gruda na beira visível.
                "group/bar absolute flex touch-none items-center gap-1 overflow-clip rounded-md border px-1.5 text-left text-xs text-foreground select-none",
                "outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-1 focus-visible:ring-offset-background",
                draggable ? "cursor-grab active:cursor-grabbing" : "cursor-pointer",
                state === "done" ? colors.fill : state === "unassigned" ? "bg-transparent" : colors.soft,
                state === "late" ? "border-2 border-destructive" : colors.border,
                state === "unassigned" && "border-dashed border-muted-foreground",
                selected && "ring-2 ring-ring ring-offset-1 ring-offset-background",
                moving && "z-10 shadow-md",
              )}
              style={{ left, width: Math.max(width, 6), top, height }}
            />
          }
        >
          {state === "active" && elapsed ? (
            <span
              aria-hidden
              className={cn("absolute inset-y-0 left-0", colors.elapsed)}
              style={{ width: Math.min(elapsed, width) }}
            />
          ) : null}
          {/* Com o começo da barra rolado para fora, o texto acompanha a beira da coluna de nomes. */}
          <span
            className="sticky flex min-w-0 items-center gap-1"
            style={{ left: "calc(var(--gantt-left, 0px) + 6px)" }}
          >
            {icon}
            {label?.placement === "inside" ? (
              <span className="truncate font-medium">{label.text}</span>
            ) : null}
          </span>
          {bar.pinned ? <Pin aria-hidden className="relative ml-auto size-3 shrink-0" /> : null}
          {draggable && bar.locked !== "start" && width > 18 ? <ResizeGrip side="left" /> : null}
          {draggable ? <ResizeGrip side="right" /> : null}
        </TooltipTrigger>
        <TooltipContent>{bar.tooltip ?? bar.description}</TooltipContent>
      </Tooltip>
      {label?.placement === "after" ? (
        <span
          aria-hidden
          className="pointer-events-none absolute truncate rounded-sm bg-background/75 px-1 text-xs text-muted-foreground"
          style={{ left: left + width + 2, top, height, lineHeight: `${height}px` }}
        >
          {label.text}
        </span>
      ) : null}
    </>
  );
}

/** A alça de esticar: aparece na ponta ao passar o mouse (a faixa é a mesma que o arrasto reconhece). */
function ResizeGrip({ side }: { side: "left" | "right" }) {
  return (
    <span
      aria-hidden
      data-slot="gantt-grip"
      className={cn(
        "absolute inset-y-0 flex w-1.5 cursor-ew-resize items-center justify-center opacity-0 transition-opacity group-hover/bar:opacity-100 group-focus-visible/bar:opacity-100",
        side === "left" ? "left-0" : "right-0",
      )}
    >
      <span className="h-1/2 w-0.5 rounded-full bg-foreground/45" />
    </span>
  );
}

// O que pede atenção chama a atenção: o vencido é maior e cheio; o pendente é um contorno leve; o feito some no fundo.
const MILESTONE_CLASSES = {
  pending: "border-[1.5px] border-muted-foreground/70 bg-background",
  done: "bg-success/60",
  overdue: "bg-warning ring-2 ring-warning/30",
} as const;

const MILESTONE_SIZE = { pending: 8, done: 7, overdue: 10 } as const;

export function GanttMilestoneView({
  cluster,
  x,
  centerY,
}: {
  cluster: MilestoneClusterLike;
  x: number;
  centerY: number;
}) {
  const text = cluster.items.map((m) => m.label).join(", ");
  const size = MILESTONE_SIZE[cluster.state];
  return (
    <Tooltip>
      <TooltipTrigger
        render={
          <span
            role="img"
            aria-label={text}
            data-slot="gantt-milestone"
            data-state={cluster.state}
            className="absolute z-[5] rotate-45"
            style={{ left: x - size / 2, top: centerY - size / 2, width: size, height: size }}
          />
        }
      >
        {/* Vários marcos no mesmo ponto viram um losango só; a dica diz quais são (sem contador por cima). */}
        <span className={cn("absolute inset-0 rounded-[2px]", MILESTONE_CLASSES[cluster.state])} />
      </TooltipTrigger>
      <TooltipContent>{text}</TooltipContent>
    </Tooltip>
  );
}

const SUMMARY_TONES: Record<GanttSummaryTone, string> = {
  ok: "bg-success/60",
  risk: "bg-warning/70",
  late: "bg-destructive/70",
};

export function GanttSummaryBar({
  left,
  width,
  centerY,
  tone,
  label,
  avoidX,
}: {
  left: number;
  width: number;
  centerY: number;
  tone: GanttSummaryTone;
  /** Texto curto depois da barra ("até 3 dez"). */
  label?: string;
  /** Um ponto que o texto não pode cobrir (a linha do prazo): se cair em cima, o texto vai para depois dele. */
  avoidX?: number;
}) {
  const shown = Math.max(width, 4);
  const after = left + shown + 4;
  const labelLeft = avoidX !== undefined && avoidX > after - 6 && avoidX < after + 64 ? avoidX + 4 : after;
  return (
    <>
      <div
        aria-hidden
        data-slot="gantt-summary"
        className={cn("pointer-events-none absolute h-2 rounded-full", SUMMARY_TONES[tone])}
        style={{ left, width: shown, top: centerY - 4 }}
      />
      {label ? (
        <span
          aria-hidden
          className="pointer-events-none absolute rounded-sm bg-background/75 px-1 text-xs leading-4 whitespace-nowrap text-muted-foreground tabular-nums"
          style={{ left: labelLeft, top: centerY - 8 }}
        >
          {label}
        </span>
      ) : null}
    </>
  );
}
