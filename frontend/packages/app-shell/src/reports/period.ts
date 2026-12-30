// As regras puras do período de um relatório: as datas de cada atalho, o período do lado e os rótulos dos pontos da
// série. Sem React nem rede.
import { parseIsoDate, toIsoDate } from "@foundation/ui/lib/iso-date";
import { PERIOD_PRESETS, type PeriodPreset, type PeriodSearch } from "./search";

export const DEFAULT_PERIOD: PeriodPreset = "30d";

export const PERIOD_LABELS: Record<PeriodPreset, string> = {
  "7d": "Últimos 7 dias",
  "30d": "Últimos 30 dias",
  "90d": "Últimos 90 dias",
  "12m": "Últimos 12 meses",
  month: "Este mês",
  lastMonth: "Mês passado",
  quarter: "Este trimestre",
  lastQuarter: "Trimestre passado",
  year: "Este ano",
  lastYear: "Ano passado",
  custom: "Personalizado",
};

/** As datas de um relatório ("2026-10-16"), as duas inclusivas. */
export type PeriodDates = { from: string; to: string };

/** Como a API agrupa os pontos de uma série no tempo. */
export type ReportGranularity = "Day" | "Week" | "Month";

/** As datas de um atalho de período, contadas a partir de hoje (no fuso de quem usa). */
export function periodDates(
  preset: PeriodPreset,
  today: Date,
  custom?: { from?: string; to?: string },
): PeriodDates {
  const [year, month] = [today.getFullYear(), today.getMonth()];
  const day = (offset: number) => new Date(year, month, today.getDate() + offset);
  const end = toIsoDate(today);
  const quarter = Math.floor(month / 3) * 3;

  switch (preset) {
    case "7d":
      return { from: toIsoDate(day(-6)), to: end };
    case "90d":
      return { from: toIsoDate(day(-89)), to: end };
    case "12m":
      return { from: toIsoDate(new Date(year, month - 11, 1)), to: end };
    case "month":
      return { from: toIsoDate(new Date(year, month, 1)), to: end };
    case "lastMonth":
      return {
        from: toIsoDate(new Date(year, month - 1, 1)),
        to: toIsoDate(new Date(year, month, 0)),
      };
    case "quarter":
      return { from: toIsoDate(new Date(year, quarter, 1)), to: end };
    case "lastQuarter":
      return { from: toIsoDate(new Date(year, quarter - 3, 1)), to: toIsoDate(new Date(year, quarter, 0)) };
    case "lastYear":
      return { from: toIsoDate(new Date(year - 1, 0, 1)), to: toIsoDate(new Date(year - 1, 11, 31)) };
    case "year":
      return { from: toIsoDate(new Date(year, 0, 1)), to: end };
    case "custom": {
      const from = parseIsoDate(custom?.from);
      const to = parseIsoDate(custom?.to);
      if (from && to && from <= to) return { from: toIsoDate(from), to: toIsoDate(to) };
      return periodDates(DEFAULT_PERIOD, today);
    }
    default:
      return { from: toIsoDate(day(-29)), to: end };
  }
}

/** Os atalhos que andam por meses inteiros, e de quantos em quantos. */
const MONTHS_OF: Partial<Record<PeriodPreset, number>> = {
  month: 1,
  lastMonth: 1,
  quarter: 3,
  lastQuarter: 3,
  year: 12,
  lastYear: 12,
  "12m": 12,
};

/** Quantos meses inteiros vão do dia 1 de um ao último dia de outro; zero quando as datas não fecham mês. */
function wholeMonths(from: Date, to: Date): number {
  const closes = new Date(to.getFullYear(), to.getMonth() + 1, 0).getDate() === to.getDate();
  return from.getDate() === 1 && closes
    ? (to.getFullYear() - from.getFullYear()) * 12 + to.getMonth() - from.getMonth() + 1
    : 0;
}

/**
 * O período do lado (−1, o de antes; 1, o de depois), do mesmo tamanho: mês anda de mês em mês, trimestre de três
 * em três, e o resto pelo número de dias. O de agora vai só até hoje. Nulo quando não há depois.
 */
export function shiftPeriod(
  search: PeriodSearch,
  step: -1 | 1,
  today: Date = new Date(),
): PeriodSearch | null {
  const preset = search.period ?? DEFAULT_PERIOD;
  const dates = periodDates(preset, today, search);
  const from = parseIsoDate(dates.from)!;
  const to = parseIsoDate(dates.to)!;
  const now = toIsoDate(today);
  if (step === 1 && dates.to >= now) return null;

  const months = MONTHS_OF[preset] ?? (preset === "custom" ? wholeMonths(from, to) : 0);
  let next: { from: string; to: string };
  if (months) {
    const [year, month] = [from.getFullYear(), from.getMonth() + step * months];
    const end = toIsoDate(new Date(year, month + months, 0));
    next = { from: toIsoDate(new Date(year, month, 1)), to: end > now ? now : end };
  } else {
    const days = Math.round((to.getTime() - from.getTime()) / 86_400_000) + 1;
    const moved = new Date(to.getFullYear(), to.getMonth(), to.getDate() + step * days);
    const end = moved > today ? today : moved;
    next = {
      from: toIsoDate(new Date(end.getFullYear(), end.getMonth(), end.getDate() - days + 1)),
      to: toIsoDate(end),
    };
  }

  // Chegou nas datas de um atalho do mesmo passo: fica com o nome dele, que anda com o calendário.
  const named = PERIOD_PRESETS.find((candidate) => {
    if (candidate === "custom" || (MONTHS_OF[candidate] ?? 0) !== months) return false;
    const dates = periodDates(candidate, today);
    return dates.from === next.from && dates.to === next.to;
  });
  return named
    ? { period: named === DEFAULT_PERIOD ? undefined : named, from: undefined, to: undefined }
    : { period: "custom", ...next };
}

const dayMonth = new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit" });
const longDay = new Intl.DateTimeFormat("pt-BR", { weekday: "short", day: "numeric", month: "short" });
const shortMonth = new Intl.DateTimeFormat("pt-BR", { month: "short" });
const monthYear = new Intl.DateTimeFormat("pt-BR", { month: "long", year: "numeric" });
const shortMonthYear = new Intl.DateTimeFormat("pt-BR", { month: "short", year: "2-digit" });

/** O período passa de um ano para o outro? Então o rótulo do mês diz o ano. */
export const spansYears = ({ from, to }: PeriodDates): boolean => from.slice(0, 4) !== to.slice(0, 4);

/** O rótulo curto do eixo e o título da dica de um ponto da série. */
export function bucketLabels(start: string, granularity: ReportGranularity, spansYears: boolean) {
  const date = parseIsoDate(start) ?? new Date(start);
  switch (granularity) {
    case "Day":
      return { axis: dayMonth.format(date), title: capitalize(longDay.format(date)) };
    case "Week":
      return { axis: dayMonth.format(date), title: `Semana de ${dayMonth.format(date)}` };
    default:
      return {
        axis: (spansYears ? shortMonthYear : shortMonth).format(date).replace(".", ""),
        title: capitalize(monthYear.format(date)),
      };
  }
}

/** "Outubro de 2026" para o mês de previsão. */
export function monthTitle(month: string): string {
  return capitalize(monthYear.format(parseIsoDate(month) ?? new Date(month)));
}

export function monthAxis(month: string): string {
  return shortMonth.format(parseIsoDate(month) ?? new Date(month)).replace(".", "");
}

/** O nome do período: o do atalho ou, quando as datas fecham um mês só, o do mês ("Agosto de 2026"). */
export function periodName(preset: PeriodPreset, from: string, to: string): string {
  const [start, end] = [parseIsoDate(from), parseIsoDate(to)];
  return preset === "custom" && start && end && wholeMonths(start, end) === 1
    ? monthTitle(from)
    : PERIOD_LABELS[preset];
}

/** A frase do período, para os subtítulos: "de 17/09 a 16/10". */
export function describePeriod(from: string, to: string): string {
  const start = parseIsoDate(from);
  const end = parseIsoDate(to);
  if (!start || !end) return "";
  const withYear = new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" });
  const format = start.getFullYear() === end.getFullYear() ? dayMonth : withYear;
  return `de ${format.format(start)} a ${format.format(end)}`;
}

function capitalize(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** O período da URL já em datas. */
export const datesOf = (search: PeriodSearch, today: Date = new Date()): PeriodDates =>
  periodDates(search.period ?? DEFAULT_PERIOD, today, search);

/** A frase do topo da tela: "Este mês, de 01/12 a 28/12, comparado com o mesmo período do ano passado." */
export function periodSentence(
  search: PeriodSearch & { compare?: "lastYear" },
  today: Date = new Date(),
): string {
  const { from, to } = datesOf(search, today);
  const base = search.compare ? "o mesmo período do ano passado" : "o mesmo número de dias antes";
  return `${periodName(search.period ?? DEFAULT_PERIOD, from, to)}, ${describePeriod(from, to)}, comparado com ${base}.`;
}
