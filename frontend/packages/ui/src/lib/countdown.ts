// A regra pura da contagem regressiva: quanto falta (ou quanto passou) até um prazo, por extenso curto, e quão
// urgente isso é. Sem relógio próprio: quem chama passa o "agora", para a prova e a tela contarem igual.
import { parseIsoDate } from "@foundation/ui/lib/iso-date";

/** Atrasado, vence nas próximas 24 h, nos próximos 3 dias, ou com folga. */
export type Urgency = "overdue" | "critical" | "soon" | "ok";

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

/**
 * O instante do prazo. Um dia sem hora ("2026-10-15") vale até o fim dele (23:59:59 daqui): a proposta que
 * vence hoje ainda está em dia hoje à tarde.
 */
export function deadlineOf(value: string | Date): Date | undefined {
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? undefined : value;
  const day = parseIsoDate(value);
  if (day) return new Date(day.getFullYear(), day.getMonth(), day.getDate(), 23, 59, 59, 999);
  const instant = new Date(value);
  return Number.isNaN(instant.getTime()) ? undefined : instant;
}

/** Quão urgente é o prazo, pelo tempo que falta. */
export function urgencyOf(deadline: Date, now: Date = new Date()): Urgency {
  const left = deadline.getTime() - now.getTime();
  if (left < 0) return "overdue";
  if (left < DAY) return "critical";
  if (left < 3 * DAY) return "soon";
  return "ok";
}

/** "2 dias", "1 dia e 4 h", "3 h e 20 min", "12 min", "menos de 1 min". */
export function durationLabel(milliseconds: number): string {
  const total = Math.abs(milliseconds);
  if (total < MINUTE) return "menos de 1 min";
  const days = Math.floor(total / DAY);
  const hours = Math.floor((total % DAY) / HOUR);
  const minutes = Math.floor((total % HOUR) / MINUTE);
  if (days >= 3) return `${days} dias`;
  if (days >= 1)
    return hours > 0 ? `${plural(days, "dia", "dias")} e ${hours} h` : plural(days, "dia", "dias");
  if (hours >= 1) return minutes > 0 ? `${hours} h e ${minutes} min` : `${hours} h`;
  return `${minutes} min`;
}

/** A frase da contagem: "faltam 2 dias", "falta 1 dia", "atrasado há 3 h". */
export function countdownLabel(deadline: Date, now: Date = new Date()): string {
  const left = deadline.getTime() - now.getTime();
  const span = durationLabel(left);
  if (left < 0) return `atrasado há ${span}`;
  return `${startsSingular(left) ? "falta" : "faltam"} ${span}`;
}

/** De quanto em quanto tempo a contagem se atualiza: a cada minuto perto do prazo, a cada hora longe dele. */
export function refreshEvery(deadline: Date, now: Date = new Date()): number {
  return Math.abs(deadline.getTime() - now.getTime()) < 2 * DAY ? MINUTE : HOUR;
}

function plural(count: number, one: string, many: string) {
  return `${count} ${count === 1 ? one : many}`;
}

/** "falta 1 dia", "falta 1 h", mas "faltam 2 dias", "faltam 12 min". */
function startsSingular(left: number) {
  const days = Math.floor(left / DAY);
  if (days >= 1) return days === 1;
  const hours = Math.floor(left / HOUR);
  if (hours >= 1) return hours === 1;
  return Math.floor(left / MINUTE) <= 1;
}
