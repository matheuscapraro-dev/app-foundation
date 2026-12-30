// O mesmo conteúdo do Gantt em lista: uma seção por linha, uma entrada por barra, com datas e estado
// por extenso. É a vista do celular e a alternativa para quem usa leitor de tela.
import { CircleAlert, CircleHelp, Check, Pin } from "lucide-react";
import type { ReactNode } from "react";
import type { GanttBar, GanttBarState, GanttRow } from "@foundation/ui/lib/gantt-types";
import { shortDateLabel } from "@foundation/ui/lib/gantt-scale";
import { paletteClasses } from "@foundation/ui/lib/palette";
import { cn } from "@foundation/ui/lib/utils";

const STATE_TEXT: Record<GanttBarState, string> = {
  planned: "Planejada",
  active: "Em andamento",
  done: "Concluída",
  late: "Atrasada",
  unassigned: "Sem responsável",
};

const STATE_ICON: Partial<Record<GanttBarState, ReactNode>> = {
  done: <Check aria-hidden className="size-3.5" />,
  late: <CircleAlert aria-hidden className="size-3.5 text-destructive" />,
  unassigned: <CircleHelp aria-hidden className="size-3.5 text-muted-foreground" />,
};

type GanttListProps = {
  rows: GanttRow[];
  label: string;
  onBarActivate?: (barId: string) => void;
  /** Texto do estado, se o app chamar diferente ("Sem fornecedor"). */
  stateText?: Partial<Record<GanttBarState, string>>;
  empty?: ReactNode;
  className?: string;
};

export function GanttList({ rows, label, onBarActivate, stateText, empty, className }: GanttListProps) {
  if (rows.length === 0) return <div className="p-4 text-sm text-muted-foreground">{empty}</div>;
  return (
    <div role="list" aria-label={label} data-slot="gantt-list" className={cn("grid gap-3", className)}>
      {rows.map((row) => (
        <section
          key={row.id}
          role="listitem"
          aria-label={row.textLabel}
          className={cn("rounded-lg border border-border bg-card", (row.depth ?? 0) > 0 && "ml-4")}
        >
          <header className="flex items-center gap-2 border-b border-border px-3 py-2 text-sm">
            <span className={cn("min-w-0 flex-1 truncate", (row.depth ?? 0) === 0 && "font-medium")}>
              {row.label}
            </span>
            {row.badge}
            {row.deadline ? (
              <span className="shrink-0 text-xs text-muted-foreground">
                prometido {shortDateLabel(row.deadline)}
              </span>
            ) : null}
          </header>
          {(row.bars ?? []).length ? (
            <ul className="divide-y divide-border">
              {(row.bars ?? []).map((bar) => (
                <ListBar key={bar.id} bar={bar} onActivate={onBarActivate} stateText={stateText} />
              ))}
            </ul>
          ) : null}
          {(row.milestones ?? []).length ? (
            <p className="px-3 py-2 text-xs text-muted-foreground">
              {(row.milestones ?? [])
                .map(
                  (m) =>
                    `${m.label} ${shortDateLabel(m.date)}${m.state === "done" ? " (feito)" : m.state === "overdue" ? " (vencido)" : ""}`,
                )
                .join(" · ")}
            </p>
          ) : null}
        </section>
      ))}
    </div>
  );
}

function ListBar({
  bar,
  onActivate,
  stateText,
}: {
  bar: GanttBar;
  onActivate?: (barId: string) => void;
  stateText?: Partial<Record<GanttBarState, string>>;
}) {
  const state = bar.state ?? "planned";
  return (
    <li>
      <button
        type="button"
        onClick={() => onActivate?.(bar.id)}
        aria-label={bar.description}
        className="flex w-full items-center gap-2 px-3 py-2.5 text-left text-sm outline-none hover:bg-muted/50 focus-visible:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
      >
        <span aria-hidden className={cn("h-8 w-1 shrink-0 rounded-full", paletteClasses(bar.color).solid)} />
        <span className="min-w-0 flex-1">
          <span className="block truncate font-medium">{bar.label ?? bar.description}</span>
          <span className="flex items-center gap-1 text-xs text-muted-foreground">
            {STATE_ICON[state]}
            {stateText?.[state] ?? STATE_TEXT[state]} · {shortDateLabel(bar.start)} a{" "}
            {shortDateLabel(bar.end)}
            {bar.pinned ? <Pin aria-label="data fixada" className="size-3" /> : null}
          </span>
        </span>
      </button>
    </li>
  );
}
