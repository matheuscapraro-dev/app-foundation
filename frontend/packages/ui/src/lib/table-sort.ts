// A ordem de uma lista pela coluna em que a pessoa clicou. Funções puras: a tela guarda a ordem onde
// guarda os filtros (na URL, como texto) e ordena as linhas que já tem, ou manda a ordem ao servidor.

export type SortDirection = "asc" | "desc";

/** A coluna e o sentido. Sem ordem escolhida (`undefined`), vale a ordem padrão da lista. */
export type TableSort<Column extends string = string> = { by: Column; direction: SortDirection };

/**
 * O próximo estado ao clicar numa coluna: o primeiro clique ordena no sentido natural dela (texto de A a
 * Z; para data e valor, a tela pode pedir `desc`), o segundo inverte e o terceiro volta à ordem padrão.
 */
export function nextSort<Column extends string>(
  current: TableSort<Column> | undefined,
  column: Column,
  first: SortDirection = "asc",
): TableSort<Column> | undefined {
  if (current?.by !== column) {
    return { by: column, direction: first };
  }
  return current.direction === first
    ? { by: column, direction: first === "asc" ? "desc" : "asc" }
    : undefined;
}

/** A ordem como texto para a URL: `due` (crescente) ou `-due` (decrescente). */
export const formatSort = (sort: TableSort | undefined): string | undefined =>
  sort ? `${sort.direction === "desc" ? "-" : ""}${sort.by}` : undefined;

/** Lê o texto da URL; coluna que a lista não tem (link antigo, digitado à mão) conta como sem ordem. */
export function parseSort<Column extends string>(
  value: string | undefined,
  columns: readonly Column[],
): TableSort<Column> | undefined {
  if (!value) {
    return undefined;
  }
  const descending = value.startsWith("-");
  const by = (descending ? value.slice(1) : value) as Column;
  return columns.includes(by) ? { by, direction: descending ? "desc" : "asc" } : undefined;
}

/** O valor de uma linha numa coluna, para comparar. Vazio (`null`, `undefined`, `""`) vai sempre para o fim. */
export type SortValue = string | number | boolean | Date | null | undefined;

const collator = new Intl.Collator("pt-BR", { numeric: true, sensitivity: "base" });

const isEmpty = (value: SortValue): value is null | undefined | "" =>
  value === null || value === undefined || value === "";

function compareValues(left: SortValue, right: SortValue): number {
  if (typeof left === "string" && typeof right === "string") {
    return collator.compare(left, right);
  }
  const a = left instanceof Date ? left.getTime() : Number(left);
  const b = right instanceof Date ? right.getTime() : Number(right);
  return a === b ? 0 : a < b ? -1 : 1;
}

/**
 * As linhas na ordem pedida, numa lista nova. Sem ordem, devolve a própria lista (a ordem padrão, que
 * veio do servidor). O empate mantém a ordem padrão, e o vazio fica no fim nos dois sentidos.
 */
export function sortRows<Row, Column extends string>(
  rows: readonly Row[],
  sort: TableSort<Column> | undefined,
  values: Record<Column, (row: Row) => SortValue>,
): readonly Row[] {
  if (!sort) {
    return rows;
  }
  const read = values[sort.by];
  const sign = sort.direction === "asc" ? 1 : -1;
  return rows
    .map((row, index) => ({ row, index, value: read(row) }))
    .sort((left, right) => {
      const leftEmpty = isEmpty(left.value);
      const rightEmpty = isEmpty(right.value);
      if (leftEmpty || rightEmpty) {
        return leftEmpty === rightEmpty ? left.index - right.index : leftEmpty ? 1 : -1;
      }
      return sign * compareValues(left.value, right.value) || left.index - right.index;
    })
    .map((entry) => entry.row);
}
