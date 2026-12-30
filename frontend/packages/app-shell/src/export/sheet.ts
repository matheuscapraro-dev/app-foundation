// A descrição do download de uma lista: cada app diz o nome, as colunas e os recortes ("o que está na
// tela", "tudo"), e a janela de download cuida do resto (formato, colunas, período, abas).
import type { SheetSource } from "./collect";
import type { SheetColumn } from "./column";

export type { CellValue, ColumnKind, SheetColumn } from "./column";
export { MAX_SHEET_ROWS, SHEET_PAGE_SIZE, type SheetPage, type SheetSource } from "./collect";

export type SheetFormat = "xlsx" | "csv" | "pdf";

/** Um recorte do que se pode baixar. */
export type SheetScope<T> = {
  id: string;
  /** "O que está na tela", "Todas as contas". */
  label: string;
  /** Uma linha que diz o que entra ("Com a busca e os filtros de agora"). */
  description?: string;
  /** Quantas linhas são, quando a tela já sabe. */
  count?: number;
  /** Os filtros em vigor, para a aba "Sobre" e o topo do PDF dizerem de onde saíram os números. */
  filters?: readonly { label: string; value: string | null | undefined }[];
  sources: SheetSource<T> | readonly SheetSource<T>[];
  pageSize?: number;
};

export type SheetExport<T> = {
  /** O nome do arquivo, sem data nem extensão ("contas"). Guarda também as escolhas da pessoa. */
  fileName: string;
  /** O título do arquivo ("Contas a pagar"). */
  title: string;
  columns: readonly SheetColumn<T>[];
  /** O título da coluna de data que já vem no período; sem ele, a primeira coluna de data. */
  period?: string;
  /** O primeiro já vem escolhido. */
  scopes: readonly [SheetScope<T>, ...SheetScope<T>[]];
};

/** O nome do arquivo com a data de hoje: "contas-2026-10-11". */
export function datedName(base: string, now: Date = new Date()): string {
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${base}-${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}
