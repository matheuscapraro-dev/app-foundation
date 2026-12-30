// A escala do Gantt: dia → pixel e pixel → dia, em cada zoom, com os dias não úteis sombreados e,
// se pedido, mais estreitos. Código puro (sem tela), testado à parte.
import type { GanttZoom } from "@foundation/ui/lib/gantt-types";

const DAY_MS = 86_400_000;

/** Largura de um dia útil em cada zoom. */
export const DAY_WIDTH: Record<GanttZoom, number> = { day: 40, week: 16, month: 5 };

/** Quanto um dia não útil ocupa quando os fins de semana estão comprimidos. */
const COMPRESSED_FACTOR = 0.35;

/** "2026-11-18" → número do dia (contado em UTC, sem horário de verão no meio). */
export function dayNumber(iso: string): number {
  const [y, m, d] = iso.split("-").map(Number);
  return Math.round(Date.UTC(y!, m! - 1, d!) / DAY_MS);
}

export function isoFromDayNumber(n: number): string {
  return new Date(n * DAY_MS).toISOString().slice(0, 10);
}

export function addDays(iso: string, days: number): string {
  return isoFromDayNumber(dayNumber(iso) + days);
}

/** Dias corridos de `from` até `to` (negativo se `to` vem antes). */
export function diffDays(from: string, to: string): number {
  return dayNumber(to) - dayNumber(from);
}

/** 0 = domingo … 6 = sábado. */
export function weekday(iso: string): number {
  return new Date(dayNumber(iso) * DAY_MS).getUTCDay();
}

export function isWeekday(iso: string): boolean {
  const day = weekday(iso);
  return day !== 0 && day !== 6;
}

/** O próximo dia útil depois de `iso` (ou antes, com `step` = -1). */
export function stepWorkday(iso: string, step: 1 | -1, isWorkday: (iso: string) => boolean): string {
  let next = addDays(iso, step);
  for (let guard = 0; guard < 60 && !isWorkday(next); guard++) next = addDays(next, step);
  return next;
}

export type GanttDay = {
  iso: string;
  x: number;
  width: number;
  workday: boolean;
  /** Primeiro dia do mês (rótulo do andar de cima). */
  monthStart: boolean;
  /** Segunda-feira (rótulo de semana e linha de grade). */
  weekStart: boolean;
};

export type GanttScale = {
  from: string;
  to: string;
  zoom: GanttZoom;
  /** Largura total da linha do tempo. */
  width: number;
  days: GanttDay[];
  /** Onde o dia começa. Fora do intervalo, extrapola com a largura de um dia útil. */
  x: (iso: string) => number;
  /** Onde o dia termina (início do dia seguinte). */
  xEnd: (iso: string) => number;
  /** O dia em que cai um ponto da linha do tempo. */
  dateAt: (x: number) => string;
};

export type GanttScaleOptions = {
  from: string;
  to: string;
  zoom: GanttZoom;
  isWorkday?: (iso: string) => boolean;
  compressNonWorkdays?: boolean;
  /** Largura de um dia, no lugar da do zoom (para o intervalo caber na tela). */
  dayWidth?: number;
};

export function createGanttScale({
  from,
  to,
  zoom,
  isWorkday = isWeekday,
  compressNonWorkdays = false,
  dayWidth,
}: GanttScaleOptions): GanttScale {
  const base = dayWidth ?? DAY_WIDTH[zoom];
  const first = dayNumber(from);
  const count = Math.max(1, dayNumber(to) - first + 1);
  const offsets = new Array<number>(count + 1);
  const days: GanttDay[] = [];
  offsets[0] = 0;
  for (let i = 0; i < count; i++) {
    const iso = isoFromDayNumber(first + i);
    const workday = isWorkday(iso);
    const width = !workday && compressNonWorkdays ? base * COMPRESSED_FACTOR : base;
    days.push({
      iso,
      x: offsets[i]!,
      width,
      workday,
      monthStart: iso.endsWith("-01"),
      weekStart: weekday(iso) === 1,
    });
    offsets[i + 1] = offsets[i]! + width;
  }
  const width = offsets[count]!;

  const xOfIndex = (index: number) => {
    if (index < 0) return index * base;
    if (index > count) return width + (index - count) * base;
    return offsets[index]!;
  };

  const dateAt = (x: number) => {
    if (x < 0) return isoFromDayNumber(first + Math.floor(x / base));
    if (x >= width) return isoFromDayNumber(first + count + Math.floor((x - width) / base));
    let lo = 0;
    let hi = count - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if (offsets[mid]! <= x) lo = mid;
      else hi = mid - 1;
    }
    return isoFromDayNumber(first + lo);
  };

  return {
    from,
    to,
    zoom,
    width,
    days,
    x: (iso) => xOfIndex(dayNumber(iso) - first),
    xEnd: (iso) => xOfIndex(dayNumber(iso) - first + 1),
    dateAt,
  };
}

const monthFormat = new Intl.DateTimeFormat("pt-BR", { month: "short", timeZone: "UTC" });
const fullFormat = new Intl.DateTimeFormat("pt-BR", { day: "numeric", month: "long", timeZone: "UTC" });

/** "nov", "dez" (sem o ponto que o Intl põe). */
export function monthLabel(iso: string): string {
  return monthFormat.format(new Date(dayNumber(iso) * DAY_MS)).replace(".", "");
}

/** "18 de novembro", para leitores de tela. */
export function longDateLabel(iso: string): string {
  return fullFormat.format(new Date(dayNumber(iso) * DAY_MS));
}

/** "18/11". */
export function shortDateLabel(iso: string): string {
  return `${iso.slice(8, 10)}/${iso.slice(5, 7)}`;
}
