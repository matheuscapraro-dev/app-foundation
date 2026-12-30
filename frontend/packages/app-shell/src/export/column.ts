// O que é uma coluna da planilha e como cada tipo de valor vira texto. O mesmo tipo vale para os três
// formatos: no Excel vira formato de número e de data de verdade; no CSV e no PDF, texto em português.

export type CellValue = string | number | boolean | null | undefined;

/**
 * O tipo da coluna:
 * - `text` (padrão): texto; sim ou não também.
 * - `integer`, `number`: quantidades. `currency`: reais. `percent`: fração de 0 a 1.
 * - `date`: um dia ("2026-12-15") ou um instante, do qual fica só o dia. `datetime`: dia e hora.
 */
export type ColumnKind = "text" | "integer" | "number" | "currency" | "percent" | "date" | "datetime";

export type SheetColumn<T> = {
  /** O título, único na planilha: é também a chave da escolha que a pessoa deixou guardada. */
  header: string;
  /** O valor cru da linha (a data como a API manda, o número sem formatar). */
  value: (row: T) => CellValue;
  kind?: ColumnKind;
  /** Vem desmarcada: ids, códigos internos, o que só interessa às vezes. */
  optional?: boolean;
  /** Soma no rodapé. Por padrão, só as colunas em reais. */
  total?: boolean;
  /** Deixa a pessoa separar o Excel em abas por esta coluna (situação, responsável). */
  groupable?: boolean;
  /** O endereço do registro no app ("/deals/123"): no Excel, a célula vira um link. */
  href?: (row: T) => string | null | undefined;
};

export const isDateKind = (kind: ColumnKind | undefined) => kind === "date" || kind === "datetime";

export const isNumberKind = (kind: ColumnKind | undefined) =>
  kind === "integer" || kind === "number" || kind === "currency" || kind === "percent";

export const hasTotal = <T>(column: SheetColumn<T>) => column.total ?? column.kind === "currency";

const DAY = /^(\d{4})-(\d{2})-(\d{2})$/;

/** A data como o relógio da pessoa mostra. Um dia sem hora não muda com o fuso. */
export function toLocalDate(value: CellValue): Date | null {
  if (typeof value !== "string" || !value) return null;
  const day = DAY.exec(value);
  const date = day ? new Date(Number(day[1]), Number(day[2]) - 1, Number(day[3])) : new Date(value);
  return Number.isNaN(date.getTime()) ? null : date;
}

const pad = (value: number) => String(value).padStart(2, "0");

/** O dia no formato da API ("2026-12-15"), para comparar com o período escolhido. */
export function toDay(value: CellValue): string | null {
  const date = toLocalDate(value);
  return date ? `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}` : null;
}

const formatters = {
  integer: new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 0 }),
  number: new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 2 }),
  currency: new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" }),
  percent: new Intl.NumberFormat("pt-BR", { style: "percent", maximumFractionDigits: 1 }),
};

const dateFormatter = new Intl.DateTimeFormat("pt-BR", {
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
});

const timeFormatter = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" });

/** O valor como se lê na tela ("R$ 1.234,50", "15/12/2026 14:30", "Sim"). */
export function displayText(value: CellValue, kind: ColumnKind = "text"): string {
  if (value === null || value === undefined) return "";
  if (typeof value === "boolean") return value ? "Sim" : "Não";
  if (typeof value === "number") {
    const known = kind === "integer" || kind === "currency" || kind === "percent" ? kind : "number";
    return formatters[known].format(value);
  }
  if (isDateKind(kind)) {
    const date = toLocalDate(value);
    if (!date) return value;
    const day = dateFormatter.format(date);
    return kind === "datetime" ? `${day} ${timeFormatter.format(date)}` : day;
  }
  return value;
}
