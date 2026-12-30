// De onde vêm as linhas: uma lista paginada da API, ou várias juntas, como as três fases das contas ou
// todos os funis.

/** Uma página de uma lista da API, como os apps devolvem (`PagedResult`). */
export type SheetPage<T> = { items: T[]; totalPages: number; totalCount: number };

/** Busca uma página (começa em 1) com o tamanho pedido. */
export type SheetSource<T> = (page: number, pageSize: number) => Promise<SheetPage<T>>;

/** O máximo de linhas de um arquivo: mais que isso trava o navegador. */
export const MAX_SHEET_ROWS = 20_000;

/** O tamanho de página que as APIs da plataforma aceitam no máximo. */
export const SHEET_PAGE_SIZE = 100;

export type CollectOptions<T> = {
  max?: number;
  pageSize?: number;
  /** Fica só o que passa aqui (o período escolhido); o resto não conta para o máximo. */
  keep?: (row: T) => boolean;
  /** Quantas linhas já foram lidas da API. */
  onProgress?: (read: number) => void;
  signal?: AbortSignal;
};

/**
 * Busca as linhas de todas as fontes, uma depois da outra e página por página, até acabar ou chegar ao
 * máximo. Devolve as linhas e se ficou alguma de fora.
 */
export async function collectRows<T>(
  sources: SheetSource<T> | readonly SheetSource<T>[],
  { max = MAX_SHEET_ROWS, pageSize = SHEET_PAGE_SIZE, keep, onProgress, signal }: CollectOptions<T> = {},
): Promise<{ rows: T[]; truncated: boolean }> {
  const rows: T[] = [];
  let read = 0;
  for (const source of typeof sources === "function" ? [sources] : sources) {
    for (let page = 1; ; page++) {
      signal?.throwIfAborted();
      const { items, totalPages } = await source(page, pageSize);
      signal?.throwIfAborted();
      read += items.length;
      const kept = keep ? items.filter(keep) : items;
      const left = max - rows.length;
      // Passou do máximo: leva o que cabe e avisa que ficou algo de fora.
      if (kept.length > left) {
        rows.push(...kept.slice(0, left));
        return { rows, truncated: true };
      }
      rows.push(...kept);
      onProgress?.(read);
      if (page >= totalPages || items.length === 0) break;
    }
  }
  return { rows, truncated: false };
}
