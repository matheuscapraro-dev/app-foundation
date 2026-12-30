// O que os formatos recebem prontos: as linhas já buscadas, as colunas escolhidas e o contexto do
// arquivo (quem baixou, quando, com que filtros).
import { hasTotal, type SheetColumn } from "./column";

export type SheetDocument<T> = {
  title: string;
  columns: readonly SheetColumn<T>[];
  rows: readonly T[];
  /** "O que entra", o período, os filtros…: a aba "Sobre" e o topo do PDF. */
  about: readonly { label: string; value: string }[];
};

/** As linhas separadas pelo valor de uma coluna, na ordem em que aparecem. */
export function groupRows<T>(rows: readonly T[], label: (row: T) => string): { label: string; rows: T[] }[] {
  const groups = new Map<string, T[]>();
  for (const row of rows) {
    const key = label(row) || "Sem valor";
    const group = groups.get(key);
    if (group) group.push(row);
    else groups.set(key, [row]);
  }
  return [...groups].map(([key, items]) => ({ label: key, rows: items }));
}

function sumColumn<T>(column: SheetColumn<T>, rows: readonly T[]): number | null {
  let sum: number | null = null;
  for (const row of rows) {
    const value = column.value(row);
    if (typeof value === "number") sum = (sum ?? 0) + value;
  }
  return sum;
}

/** A soma de cada coluna que soma; nulo nas outras. Com uma linha só não há o que somar. */
export function columnTotals<T>(
  columns: readonly SheetColumn<T>[],
  rows: readonly T[],
): { totals: (number | null)[]; labelAt: number; visible: boolean } {
  const totals = columns.map((column) => (hasTotal(column) ? sumColumn(column, rows) : null));
  return {
    totals,
    // "Total" vai na primeira coluna sem soma, quase sempre a do nome.
    labelAt: totals.indexOf(null),
    visible: rows.length > 1 && totals.some((total) => total !== null),
  };
}
