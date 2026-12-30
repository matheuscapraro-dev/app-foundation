// O cabeçalho do tempo, fixo no alto: meses em cima e dias (ou semanas) embaixo, com o "hoje" marcado.
import type { ReactNode } from "react";
import { dayNumber, monthLabel, type GanttScale } from "@foundation/ui/lib/gantt-scale";
import { HEADER_HEIGHT } from "@foundation/ui/lib/gantt-layout";
import { cn } from "@foundation/ui/lib/utils";

// Três letras: "S" sozinho seria segunda, sexta ou sábado.
const WEEKDAY_SHORT = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];

type HeaderProps = {
  scale: GanttScale;
  leftWidth: number;
  today: string;
  /** O título da coluna da esquerda ("Pedido / peça"). */
  corner: ReactNode;
  /** A alça para mudar a largura da coluna da esquerda. */
  resizeHandle?: ReactNode;
  /** Leva a linha do tempo até hoje (o botão "Hoje" no canto). */
  onToday?: () => void;
  /** A data que vale para todas as linhas, com o nome escrito no cabeçalho ("Prometido 08/12"). */
  deadline?: { date: string; label: string };
};

/** Um rótulo de dia a menos que isto do selo de hoje fica escondido: o selo cobre e os dois viram borrão. */
const TODAY_CLEARANCE = 22;

export function GanttHeader({
  scale,
  leftWidth,
  today,
  corner,
  resizeHandle,
  onToday,
  deadline,
}: HeaderProps) {
  const months = monthSegments(scale);
  const todayNumber = dayNumber(today);
  const todayX = scale.x(today);
  return (
    <div
      data-slot="gantt-header"
      className="sticky top-0 z-20 flex border-b border-border bg-background"
      style={{ height: HEADER_HEIGHT, width: leftWidth + scale.width }}
    >
      <div
        className="sticky left-0 z-30 flex shrink-0 items-end border-r border-border bg-background px-3 pb-1.5 text-xs font-medium text-muted-foreground"
        style={{ width: leftWidth }}
      >
        <span className="min-w-0 flex-1 truncate">{corner}</span>
        {onToday ? (
          <button
            type="button"
            onClick={onToday}
            title="Ir para hoje (T)"
            className="-mb-0.5 shrink-0 rounded-md px-1.5 py-0.5 text-[11px] font-medium text-primary outline-none hover:bg-muted hover:underline focus-visible:ring-2 focus-visible:ring-ring"
          >
            Hoje
          </button>
        ) : null}
        {resizeHandle}
      </div>
      <div aria-hidden className="relative shrink-0" style={{ width: scale.width }}>
        {months.map((month) => (
          <div
            key={month.iso}
            className="absolute top-0 h-6 truncate border-l border-border px-1.5 text-xs leading-6 font-medium text-foreground"
            style={{ left: month.x, width: month.width }}
          >
            {month.width >= 30 ? month.label : null}
          </div>
        ))}
        {scale.days.map((day) => {
          const isToday = dayNumber(day.iso) === todayNumber;
          const label = bottomLabel(scale, day.iso, day.weekStart, day.width);
          if (!label && !isToday) return null;
          if (!isToday && scale.zoom !== "day" && Math.abs(day.x - todayX) < TODAY_CLEARANCE) return null;
          return (
            <div
              key={day.iso}
              className={cn(
                "absolute top-6 h-6 text-center text-[10px] leading-6 tabular-nums",
                day.workday ? "text-muted-foreground" : "text-muted-foreground/60",
                isToday && "font-semibold text-primary",
              )}
              style={{
                left: day.x,
                width: scale.zoom === "day" ? day.width : Math.max(day.width, 22),
              }}
            >
              {label ?? Number(day.iso.slice(8))}
            </div>
          );
        })}
        {deadline ? (
          <div
            data-slot="gantt-deadline-flag"
            className="absolute top-0.5 z-10 border-r-2 border-destructive bg-background px-1.5 text-[11px] leading-5 font-medium whitespace-nowrap text-destructive"
            style={{ right: scale.width - scale.xEnd(deadline.date) }}
          >
            {deadline.label}
          </div>
        ) : null}
      </div>
    </div>
  );
}

/** O fundo da linha do tempo: dias não úteis sombreados, linhas das segundas e a linha de hoje. */
export function GanttBackdrop({
  scale,
  leftWidth,
  today,
  deadline,
}: {
  scale: GanttScale;
  leftWidth: number;
  today: string;
  /** A data que vale para todas as linhas: uma linha vermelha de cima a baixo. */
  deadline?: string;
}) {
  const todayX = scale.x(today);
  const showToday = todayX >= 0 && todayX <= scale.width;
  return (
    <div
      aria-hidden
      className="pointer-events-none absolute inset-y-0"
      style={{ left: leftWidth, width: scale.width }}
    >
      {scale.days.map((day) =>
        !day.workday ? (
          <div
            key={day.iso}
            className="absolute inset-y-0 bg-muted/60"
            style={{ left: day.x, width: day.width }}
          />
        ) : day.weekStart && scale.zoom !== "month" ? (
          <div key={day.iso} className="absolute inset-y-0 w-px bg-border/50" style={{ left: day.x }} />
        ) : null,
      )}
      {deadline ? (
        <div
          className="absolute inset-y-0 w-0.5 bg-destructive/70"
          style={{ left: scale.xEnd(deadline) - 1 }}
        />
      ) : null}
      {showToday ? (
        <div
          data-slot="gantt-today"
          className="absolute inset-y-0 w-0.5 bg-primary/80"
          style={{ left: todayX + (scale.xEnd(today) - todayX) / 2 - 1 }}
        />
      ) : null}
    </div>
  );
}

type MonthSegment = { iso: string; x: number; width: number; label: string };

function monthSegments(scale: GanttScale): MonthSegment[] {
  const segments: MonthSegment[] = [];
  for (const day of scale.days) {
    const last = segments.at(-1);
    if (!last || day.monthStart) {
      const year = day.iso.slice(0, 4);
      const label =
        day.iso.slice(5, 7) === "01" || !last ? `${monthLabel(day.iso)} ${year}` : monthLabel(day.iso);
      segments.push({ iso: day.iso, x: day.x, width: day.width, label });
    } else {
      last.width += day.width;
    }
  }
  return segments;
}

/** No zoom de dia, todo dia tem número (e a inicial, se couber); nos outros, só as segundas. */
function bottomLabel(scale: GanttScale, iso: string, weekStart: boolean, width: number): string | null {
  const day = Number(iso.slice(8));
  if (scale.zoom === "day") {
    const weekdayIndex = new Date(dayNumber(iso) * 86_400_000).getUTCDay();
    return width >= 36 ? `${WEEKDAY_SHORT[weekdayIndex]} ${day}` : String(day);
  }
  return weekStart ? String(day) : null;
}

/**
 * A trama dos dias não úteis por cima das barras: a barra que atravessa um feriado ou um fim de semana fica riscada
 * ali, para ler que a etapa passa por esses dias sem trabalhar neles. Não pega clique nem arrasto.
 */
export function GanttOffDayVeil({ scale, leftWidth }: { scale: GanttScale; leftWidth: number }) {
  return (
    <div
      aria-hidden
      className="pointer-events-none absolute inset-y-0 z-[1]"
      style={{ left: leftWidth, width: scale.width }}
    >
      {scale.days.map((day) =>
        day.workday ? null : (
          <div
            key={day.iso}
            className="absolute inset-y-0 bg-[repeating-linear-gradient(135deg,var(--color-muted-foreground)_0_1px,transparent_1px_6px)] opacity-35"
            style={{ left: day.x, width: day.width }}
          />
        ),
      )}
    </div>
  );
}
