// Os números de um relatório por extenso e a comparação com o outro período. Regras puras, iguais em todo app.
const LOCALE = "pt-BR";

export type ReportComparison = "PreviousPeriod" | "LastYear";

/** Um número do período e o do período com que se compara; nulo quando não há base. */
export type ReportMetric = { current: number | null; previous: number | null };

/** As opções de "valor em reais" e de taxa, para o `AnimatedNumber`. */
export const CURRENCY_FORMAT = { style: "currency", currency: "BRL" } as const;
export const RATE_FORMAT = { style: "percent", maximumFractionDigits: 1 } as const;

const numberFormatter = new Intl.NumberFormat(LOCALE);
const decimalFormatter = new Intl.NumberFormat(LOCALE, { maximumFractionDigits: 1 });
const percentFormatter = new Intl.NumberFormat(LOCALE, RATE_FORMAT);
const currencyFormatter = new Intl.NumberFormat(LOCALE, CURRENCY_FORMAT);
const compactCurrencyFormatter = new Intl.NumberFormat(LOCALE, {
  ...CURRENCY_FORMAT,
  notation: "compact",
  maximumFractionDigits: 1,
});

export const formatNumber = (value: number): string => numberFormatter.format(value);
export const formatDecimal = (value: number): string => decimalFormatter.format(value);
/** "R$ 1.500,00". */
export const formatCurrency = (value: number): string => currencyFormatter.format(value);
/** "R$ 12,5 mil", para pouco espaço. */
export const formatCompactCurrency = (value: number): string => compactCurrencyFormatter.format(value);

/** Uma taxa entre 0 e 1 em porcentagem ("62,5%"); sem base, um traço. */
export const formatRate = (value: number | null | undefined): string =>
  value === null || value === undefined ? "—" : percentFormatter.format(value);

/** "1 cotação", "3 cotações". */
export const countText = (count: number, one: string, many: string): string =>
  `${formatNumber(count)} ${count === 1 ? one : many}`;

/** Dias com uma casa ("12 dias", "1 dia", "0,5 dia"); sem base, um traço. */
export function formatDays(value: number | null | undefined): string {
  return value === null || value === undefined
    ? "—"
    : `${formatDecimal(value)} ${value >= 2 ? "dias" : "dia"}`;
}

/** Minutos por extenso curto: "8 min", "1 h 20 min", "2 dias". */
export function formatMinutes(value: number | null | undefined): string {
  if (value === null || value === undefined) return "—";
  const minutes = Math.round(value);
  if (minutes < 60) return `${formatNumber(minutes)} min`;
  if (minutes >= 24 * 60) return formatDays(Math.round((minutes / (24 * 60)) * 10) / 10);
  const rest = minutes % 60;
  return rest ? `${Math.floor(minutes / 60)} h ${rest} min` : `${minutes / 60} h`;
}

/** A parte sobre o todo; sem todo, sem conta (e não zero: "0%" diria que houve base). */
export function ratio(part: number, whole: number): number | null {
  return whole ? part / whole : null;
}

const PREVIOUS_PERIOD = "período anterior";

/** Os textos falam em "período anterior"; na comparação com o ano passado, dizem com o que comparam de verdade. */
export function comparedWith(text: string, compare: ReportComparison | undefined): string {
  return compare === "LastYear" ? text.replace(PREVIOUS_PERIOD, "mesmo período do ano passado") : text;
}

const SAME = "Igual";

export type Comparison = {
  direction: "up" | "down" | "flat";
  tone: "positive" | "negative" | "neutral";
  text: string;
  /** Só a variação ("+25%"), onde a tela já diz com o que se compara. */
  short: string;
};

/**
 * O indicador contra o período anterior, por extenso. Taxas comparam em pontos percentuais; o resto,
 * em porcentagem. `better` diz o que é bom: ciclo de venda que sobe é ruim. Sem base, sem comparação.
 */
export function compare(
  metric: ReportMetric,
  { kind = "value", better = "up" }: { kind?: "value" | "rate"; better?: "up" | "down" } = {},
): Comparison | null {
  const { current, previous } = metric;
  if (current === null || previous === null) return null;

  const toneOf = (direction: Comparison["direction"]): Comparison["tone"] =>
    direction === "flat" ? "neutral" : (direction === "up") === (better === "up") ? "positive" : "negative";

  if (kind === "rate") {
    const points = Math.round((current - previous) * 1000) / 10;
    const direction = points > 0 ? "up" : points < 0 ? "down" : "flat";
    const short = `${points > 0 ? "+" : "−"}${formatDecimal(Math.abs(points))} p.p.`;
    return {
      direction,
      tone: toneOf(direction),
      text: direction === "flat" ? "Igual ao período anterior" : `${short} que no período anterior`,
      short: direction === "flat" ? SAME : short,
    };
  }

  if (previous === 0) {
    return current === 0
      ? { direction: "flat", tone: "neutral", text: "Igual ao período anterior", short: SAME }
      : { direction: "up", tone: toneOf("up"), text: "Nada no período anterior", short: "Nada antes" };
  }

  const change = Math.round(((current - previous) / previous) * 100);
  const direction = change > 0 ? "up" : change < 0 ? "down" : "flat";
  const short = `${change > 0 ? "+" : "−"}${formatNumber(Math.abs(change))}%`;
  return {
    direction,
    tone: toneOf(direction),
    text: direction === "flat" ? "Igual ao período anterior" : `${short} que no período anterior`,
    short: direction === "flat" ? SAME : short,
  };
}
