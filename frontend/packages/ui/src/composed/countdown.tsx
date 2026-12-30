import { useEffect, useState } from "react";
import { AlarmClockIcon, CalendarClockIcon, ClockAlertIcon } from "lucide-react";
import {
  countdownLabel,
  deadlineOf,
  refreshEvery,
  urgencyOf,
  type Urgency,
} from "@foundation/ui/lib/countdown";
import { cn } from "@foundation/ui/lib/utils";

type CountdownProps = {
  /** O prazo: um dia ("2026-10-15", vale até o fim dele) ou um instante (ISO ou `Date`). */
  to: string | Date;
  /** O que vence, para o leitor de tela e o balão: "Validade da proposta", "Prazo do vendedor". */
  label?: string;
  /** Só o texto, sem o ícone (numa linha de tabela estreita). */
  compact?: boolean;
  /** O "agora" fixo, para provas e capturas; sem ele, o relógio do aparelho. */
  now?: Date;
  className?: string;
};

const TONE: Record<Urgency, string> = {
  overdue: "text-destructive",
  critical: "text-destructive",
  soon: "text-warning",
  ok: "text-muted-foreground",
};

const ICON: Record<Urgency, typeof AlarmClockIcon> = {
  overdue: ClockAlertIcon,
  critical: AlarmClockIcon,
  soon: AlarmClockIcon,
  ok: CalendarClockIcon,
};

/**
 * Quanto falta para um prazo ("faltam 2 dias e 4 h", "atrasado há 3 h"), que se atualiza sozinho: a cada minuto
 * perto do prazo, a cada hora longe dele. A cor acompanha a urgência (atrasado e menos de 24 h em vermelho, até
 * 3 dias em âmbar), mas nunca sozinha: o ícone e as palavras dizem o mesmo. O dia exato fica no `title` e no
 * `<time>`, para quem quer a data.
 */
export function Countdown({ to, label, compact = false, now: fixedNow, className }: CountdownProps) {
  const deadline = deadlineOf(to);
  const now = useNow(deadline, fixedNow);
  if (!deadline) return null;

  const urgency = urgencyOf(deadline, now);
  const text = countdownLabel(deadline, now);
  const Icon = ICON[urgency];
  const exact = deadline.toLocaleString("pt-BR", { dateStyle: "medium", timeStyle: "short" });

  return (
    <time
      dateTime={deadline.toISOString()}
      title={label ? `${label}: ${exact}` : exact}
      data-urgency={urgency}
      className={cn("inline-flex items-center gap-1 text-sm tabular-nums", TONE[urgency], className)}
    >
      {compact ? null : <Icon className="size-3.5 shrink-0" aria-hidden="true" />}
      {label ? <span className="sr-only">{label}: </span> : null}
      {text}
    </time>
  );
}

/** O relógio da contagem: um só temporizador, no ritmo que o prazo pede. */
function useNow(deadline: Date | undefined, fixed: Date | undefined) {
  const [now, setNow] = useState(() => fixed ?? new Date());
  const target = deadline?.getTime();

  useEffect(() => {
    if (fixed || target === undefined) return;
    const every = refreshEvery(new Date(target), new Date());
    const id = window.setInterval(() => setNow(new Date()), every);
    return () => window.clearInterval(id);
  }, [fixed, target]);

  return fixed ?? now;
}
