// Planilha em CSV do jeito que o Excel em português abre de primeira: ponto e vírgula entre as
// colunas, vírgula nos decimais e a marca de UTF-8 no começo (sem ela, os acentos quebram). Os números
// saem sem milhar nem "R$", para outro sistema conseguir ler.
import { displayText, type CellValue, type ColumnKind, type SheetColumn } from "./column";

const SEPARATOR = ";";
const BOM = "\uFEFF";

/**
 * Texto que a planilha leria como fórmula ("=HYPERLINK(...)") ganha um apóstrofo na frente: parte do que
 * se exporta é escrito por gente de fora. Telefone ("+55 11…") e número negativo passam como estão.
 */
const safeText = (text: string) =>
  /^[=@\t\r]/.test(text) || /^[+-](?![\d\s().-]*$)/.test(text) ? `'${text}` : text;

function cellText(value: CellValue, kind: ColumnKind | undefined): string {
  if (typeof value === "number") {
    // O resto da conta em ponto flutuante (8,200000000000001) não interessa a ninguém.
    const scaled = kind === "percent" ? value * 100 : value;
    const text = String(Number(scaled.toFixed(6))).replace(".", ",");
    return kind === "percent" ? `${text}%` : text;
  }
  return safeText(displayText(value, kind));
}

// Aspas quando o texto tem o separador, aspas ou quebra de linha; aspas internas dobram.
const quote = (text: string) => (/[;"\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text);

export function toCsv<T>(columns: readonly SheetColumn<T>[], rows: readonly T[]): string {
  const lines = [
    columns.map((column) => quote(column.header)),
    ...rows.map((row) => columns.map((column) => quote(cellText(column.value(row), column.kind)))),
  ];
  return BOM + lines.map((line) => line.join(SEPARATOR)).join("\r\n");
}
