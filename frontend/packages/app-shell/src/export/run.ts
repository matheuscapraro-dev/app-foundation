// Do que a pessoa escolheu ao arquivo: busca as linhas, recorta pelo período e entrega no formato.
import { collectRows, MAX_SHEET_ROWS } from "./collect";
import { toDay, type SheetColumn } from "./column";
import { toCsv } from "./csv";
import type { SheetDocument } from "./document";
import { MAX_PRINT_ROWS, printSheet } from "./print";
import { datedName, type SheetExport, type SheetFormat, type SheetScope } from "./sheet";

export type SheetPeriod<T> = { column: SheetColumn<T>; from?: string; to?: string };

export type SheetRequest<T> = {
  sheet: SheetExport<T>;
  scope: SheetScope<T>;
  format: SheetFormat;
  columns: readonly SheetColumn<T>[];
  period?: SheetPeriod<T> | null;
  groupBy?: SheetColumn<T> | null;
  /** Quem está baixando e de que empresa, para o arquivo dizer. */
  author?: { name: string; company?: string } | null;
  onProgress?: (read: number) => void;
  signal?: AbortSignal;
};

/** O desfecho, para o aviso. */
export type SheetOutcome = { count: number; truncated: boolean; max: number };

const XLSX_TYPE = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

const dayText = (day: string) => day.split("-").reverse().join("/");

export function periodText(from: string | undefined, to: string | undefined): string {
  if (from && to) return from === to ? dayText(from) : `de ${dayText(from)} a ${dayText(to)}`;
  if (from) return `a partir de ${dayText(from)}`;
  return to ? `até ${dayText(to)}` : "";
}

/** Passa a linha com data dentro do período; sem data, fica de fora. */
export const inPeriod =
  <T>({ column, from, to }: SheetPeriod<T>) =>
  (row: T): boolean => {
    const day = toDay(column.value(row));
    return day !== null && (!from || day >= from) && (!to || day <= to);
  };

function saveFile(fileName: string, content: BlobPart, type: string) {
  const url = URL.createObjectURL(new Blob([content], { type }));
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  link.click();
  // O navegador já pegou o arquivo; o endereço temporário pode ir embora.
  setTimeout(() => URL.revokeObjectURL(url), 0);
}

const countFormatter = new Intl.NumberFormat("pt-BR");
const nowFormatter = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });

function aboutLines<T>(
  { scope, author }: SheetRequest<T>,
  period: SheetPeriod<T> | null,
  count: number,
  truncated: boolean,
): SheetDocument<T>["about"] {
  const cut = truncated ? " (só as primeiras: passou do máximo)" : "";
  return [
    { label: "O que entra", value: scope.label },
    ...(scope.filters ?? []).flatMap(({ label, value }) => (value ? [{ label, value }] : [])),
    ...(period ? [{ label: period.column.header, value: periodText(period.from, period.to) }] : []),
    { label: "Linhas", value: countFormatter.format(count) + cut },
    ...(author?.company ? [{ label: "Empresa", value: author.company }] : []),
    {
      label: "Baixado em",
      value: nowFormatter.format(new Date()) + (author ? ` por ${author.name}` : ""),
    },
  ];
}

export async function runExport<T>(request: SheetRequest<T>): Promise<SheetOutcome> {
  const { sheet, scope, format, columns, groupBy, onProgress, signal } = request;
  const period = request.period?.from || request.period?.to ? request.period : null;
  const max = format === "pdf" ? MAX_PRINT_ROWS : MAX_SHEET_ROWS;
  const { rows, truncated } = await collectRows(scope.sources, {
    max,
    pageSize: scope.pageSize,
    keep: period ? inPeriod(period) : undefined,
    onProgress,
    signal,
  });

  const name = datedName(sheet.fileName);
  const document: SheetDocument<T> = {
    title: sheet.title,
    columns,
    rows,
    about: aboutLines(request, period, rows.length, truncated),
  };
  if (format === "csv") {
    saveFile(`${name}.csv`, toCsv(columns, rows), "text/csv;charset=utf-8");
  } else if (format === "pdf") {
    printSheet(document, name);
  } else {
    const { toXlsx } = await import("./xlsx");
    const bytes = await toXlsx(document, { groupBy });
    signal?.throwIfAborted();
    saveFile(`${name}.xlsx`, bytes as Uint8Array<ArrayBuffer>, XLSX_TYPE);
  }
  return { count: rows.length, truncated, max };
}
