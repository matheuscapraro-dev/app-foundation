// A legenda do Gantt: o que cada cor quer dizer, em palavras, com quadradinhos cheios (não parecem campos para clicar).
// Quem usa passa só os itens que aparecem no gráfico.
import { cn } from "@foundation/ui/lib/utils";

export type GanttLegendItem =
  "planned" | "unassigned" | "done" | "late" | "deadline" | "today" | "milestone" | "baseline";

const ITEMS: Record<GanttLegendItem, { label: string; swatch: string }> = {
  planned: { label: "Etapa planejada", swatch: "size-2.5 rounded-[3px] bg-tag-blue" },
  unassigned: {
    label: "Sem fornecedor",
    swatch: "size-2.5 rounded-[3px] border border-dashed border-muted-foreground",
  },
  done: { label: "Concluída", swatch: "size-2.5 rounded-[3px] bg-tag-green" },
  late: { label: "Atrasada", swatch: "size-2.5 rounded-[3px] bg-destructive" },
  deadline: { label: "Data prometida", swatch: "h-3.5 w-0.5 bg-destructive" },
  today: { label: "Hoje", swatch: "h-3.5 w-0.5 bg-primary" },
  milestone: {
    label: "Marco",
    swatch: "size-2 rotate-45 rounded-[1px] border-[1.5px] border-muted-foreground/70",
  },
  baseline: { label: "Plano aceito", swatch: "h-0.5 w-5 rounded-full bg-muted-foreground/50" },
};

export function GanttLegend({ items, className }: { items: readonly GanttLegendItem[]; className?: string }) {
  return (
    <ul
      aria-label="Legenda do Gantt"
      data-slot="gantt-legend"
      className={cn("flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted-foreground", className)}
    >
      {items.map((item) => (
        <li key={item} className="flex items-center gap-1.5">
          <span aria-hidden className={cn("inline-block shrink-0", ITEMS[item].swatch)} />
          {ITEMS[item].label}
        </li>
      ))}
    </ul>
  );
}
