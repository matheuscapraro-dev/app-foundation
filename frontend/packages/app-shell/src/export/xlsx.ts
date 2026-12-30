// O Excel formatado: cabeçalho na cor da marca e preso no topo, filtro em cada coluna, larguras pelo
// conteúdo, datas e valores de verdade (dá para somar e ordenar), total no rodapé que acompanha o filtro
// e a aba "Sobre". Este arquivo e a biblioteca só são baixados quando alguém baixa um Excel.
import { writeXlsx, type Cell, type CellStyle, type WriteSheet } from "hucre/xlsx";
import {
  displayText,
  isDateKind,
  isNumberKind,
  toLocalDate,
  type CellValue,
  type ColumnKind,
  type SheetColumn,
} from "./column";
import { columnTotals, groupRows, type SheetDocument } from "./document";
import { PAPER } from "./paper";

/** Mais abas que isto ninguém percorre; o que sobra vai junto numa última. */
export const MAX_TABS = 40;

const BRAND = { rgb: PAPER.brand };
const LINE = { style: "thin", color: { rgb: PAPER.line } } as const;
const LINK_FONT = { color: { rgb: PAPER.link }, underline: true } as const;

const MIN_WIDTH = 9;
const MAX_WIDTH = 48;

/** "A", "Z", "AA": a letra da coluna (a primeira é 0). */
export function columnLetter(index: number): string {
  let letter = "";
  for (let rest = index + 1; rest > 0; rest = Math.floor((rest - 1) / 26)) {
    letter = String.fromCharCode(65 + ((rest - 1) % 26)) + letter;
  }
  return letter;
}

/** O nome da aba como o Excel aceita: até 31 letras, sem `[]:*?/\`, sem apóstrofo nas pontas e sem repetir. */
export function tabName(wanted: string, taken: Set<string>): string {
  const clean = wanted
    .replace(/[[\]:*?/\\]/g, " ")
    .replace(/\s+/g, " ")
    .replace(/^[\s']+|[\s']+$/g, "");
  const base = clean || "Dados";
  let name = base.slice(0, 31).trim();
  for (let copy = 2; taken.has(name.toLowerCase()); copy++) {
    const suffix = ` (${copy})`;
    name = base.slice(0, 31 - suffix.length).trim() + suffix;
  }
  taken.add(name.toLowerCase());
  return name;
}

function numberFormat(kind: ColumnKind | undefined, value: CellValue): string | undefined {
  switch (kind) {
    case "currency":
      return '"R$" #,##0.00;[Red]-"R$" #,##0.00';
    case "percent":
      return "0.0%";
    case "date":
      return "dd/mm/yyyy";
    case "datetime":
      return "dd/mm/yyyy hh:mm";
    default:
      if (typeof value !== "number") return undefined;
      return kind === "integer" || Number.isInteger(value) ? "#,##0" : "#,##0.00";
  }
}

function alignment(kind: ColumnKind | undefined): CellStyle["alignment"] {
  if (isNumberKind(kind)) return { horizontal: "right", vertical: "center" };
  if (isDateKind(kind)) return { horizontal: "center", vertical: "center" };
  return { vertical: "center" };
}

/** A biblioteca grava em UTC; o relógio da pessoa vai como se fosse UTC, para a hora não mudar no arquivo. */
function excelDate(value: CellValue, kind: ColumnKind | undefined): Date | null {
  const date = toLocalDate(value);
  if (!date) return null;
  const time: [number, number] = kind === "datetime" ? [date.getHours(), date.getMinutes()] : [0, 0];
  return new Date(Date.UTC(date.getFullYear(), date.getMonth(), date.getDate(), ...time));
}

function bodyCell(value: CellValue, kind: ColumnKind | undefined, target: string | null): Cell {
  const style: CellStyle = {
    numFmt: numberFormat(kind, value),
    alignment: alignment(kind),
    border: { bottom: LINE },
  };
  if (value === null || value === undefined || value === "") return { value: null, type: "empty", style };
  if (isDateKind(kind)) {
    const date = excelDate(value, kind);
    if (date) return { value: date, type: "date", style };
  }
  const link = target ? { hyperlink: { target }, style: { ...style, font: LINK_FONT } } : { style };
  return typeof value === "number"
    ? { value, type: "number", ...link }
    : { value: displayText(value, kind), type: "string", ...link };
}

function headerCell<T>({ header, kind }: SheetColumn<T>): Cell {
  return {
    value: header,
    type: "string",
    style: {
      font: { bold: true, color: { rgb: PAPER.onBrand } },
      fill: { type: "pattern", pattern: "solid", fgColor: BRAND },
      alignment: { ...alignment(kind), wrapText: true },
    },
  };
}

function totalCell(total: number | null, kind: ColumnKind | undefined, range: string, label: boolean): Cell {
  const style: CellStyle = {
    font: { bold: true },
    fill: { type: "pattern", pattern: "solid", fgColor: { rgb: PAPER.soft } },
    border: { top: { style: "medium", color: BRAND } },
    alignment: label ? alignment("text") : alignment(kind),
    numFmt: total === null ? undefined : numberFormat(kind, total),
  };
  if (total === null) {
    return label ? { value: "Total", type: "string", style } : { value: null, type: "empty", style };
  }
  // 109 soma só o que o filtro deixa à mostra.
  const formula = `SUBTOTAL(109,${range})`;
  return { value: total, type: "formula", formula, formulaResult: total, style };
}

/** A largura pelo texto mais comprido (as primeiras linhas bastam), entre um mínimo e um máximo. */
function columnWidth<T>(column: SheetColumn<T>, rows: readonly T[], total: number | null): number {
  let longest = displayText(total, column.kind).length;
  for (const row of rows.slice(0, 500)) {
    longest = Math.max(longest, displayText(column.value(row), column.kind).length);
  }
  // O título quebra linha, mas a maior palavra dele e a seta do filtro têm de caber.
  const word = Math.max(...column.header.split(" ").map((part) => part.length)) + 4;
  return Math.min(MAX_WIDTH, Math.max(MIN_WIDTH, longest + 2, word));
}

function dataSheet<T>(
  name: string,
  title: string,
  columns: readonly SheetColumn<T>[],
  rows: readonly T[],
  origin: string,
): WriteSheet {
  const { totals, labelAt, visible } = columnTotals(columns, rows);
  const lastRow = rows.length + 1;
  return {
    name,
    columns: columns.map((column, index) => ({ width: columnWidth(column, rows, totals[index] ?? null) })),
    rows: [
      columns.map(headerCell),
      ...rows.map((row) =>
        columns.map((column) => {
          const path = column.href?.(row);
          return bodyCell(column.value(row), column.kind, path ? new URL(path, origin).href : null);
        }),
      ),
      ...(visible
        ? [
            columns.map((column, index) => {
              const letter = columnLetter(index);
              const range = `${letter}2:${letter}${lastRow}`;
              return totalCell(totals[index] ?? null, column.kind, range, index === labelAt);
            }),
          ]
        : []),
    ],
    rowDefs: new Map([[0, { height: 32 }]]),
    // O cabeçalho e a primeira coluna ficam à vista ao rolar.
    freezePane: { rows: 1, columns: columns.length > 1 ? 1 : 0 },
    autoFilter: { range: `A1:${columnLetter(columns.length - 1)}${lastRow}` },
    view: { showGridLines: false },
    pageSetup: {
      paperSize: "a4",
      orientation: columns.length > 6 ? "landscape" : "portrait",
      fitToPage: true,
      fitToWidth: 1,
      fitToHeight: 0,
      printTitlesRow: "1:1",
    },
    headerFooter: { oddHeader: `&L&B${title.replace(/&/g, "&&")}`, oddFooter: "&R&P de &N" },
  };
}

function aboutSheet(title: string, about: SheetDocument<unknown>["about"]): WriteSheet {
  return {
    name: "Sobre",
    columns: [{ width: 24 }, { width: 70 }],
    rows: [
      [{ value: title, type: "string", style: { font: { bold: true, size: 14, color: BRAND } } }],
      [],
      ...about.map(({ label, value }): Cell[] => [
        { value: label, type: "string", style: { font: { bold: true }, alignment: { vertical: "top" } } },
        { value, type: "string", style: { alignment: { vertical: "top", wrapText: true } } },
      ]),
    ],
    view: { showGridLines: false },
    pageSetup: { paperSize: "a4", fitToPage: true, fitToWidth: 1, fitToHeight: 0 },
  };
}

function tabs<T>({ title, rows }: SheetDocument<T>, groupBy: SheetColumn<T> | null | undefined) {
  const single = [{ label: title, rows }];
  if (!groupBy || rows.length === 0) return single;
  const groups = groupRows(rows, (row) => displayText(groupBy.value(row), groupBy.kind));
  if (groups.length <= MAX_TABS) return groups;
  const rest = groups.slice(MAX_TABS - 1).flatMap((group) => group.rows);
  return [...groups.slice(0, MAX_TABS - 1), { label: "Demais", rows: rest }];
}

export async function toXlsx<T>(
  sheet: SheetDocument<T>,
  { groupBy, origin = window.location.origin }: { groupBy?: SheetColumn<T> | null; origin?: string } = {},
): Promise<Uint8Array> {
  const { title, columns, about } = sheet;
  const taken = new Set(["sobre"]);
  return writeXlsx({
    defaultFont: { name: "Calibri", size: 11 },
    properties: { title, creator: "Foundation", created: new Date() },
    sheets: [
      ...tabs(sheet, groupBy).map((tab) =>
        dataSheet(tabName(tab.label, taken), title, columns, tab.rows, origin),
      ),
      aboutSheet(title, about),
    ],
  });
}
