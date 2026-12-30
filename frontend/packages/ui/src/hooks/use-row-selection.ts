import { useMemo, useState } from "react";

/** As linhas marcadas de uma lista, para agir em várias de uma vez. */
export type RowSelection = {
  /** As marcadas que estão à vista, na ordem da lista. */
  selected: string[];
  has: (id: string) => boolean;
  toggle: (id: string) => void;
  /** Se todas as linhas à vista estão marcadas, algumas ou nenhuma. */
  page: "all" | "some" | "none";
  /** Marca todas as linhas à vista; com todas marcadas, desmarca. */
  togglePage: () => void;
  clear: () => void;
};

/**
 * As linhas marcadas entre as que estão à vista (`visibleIds`, só as que podem ser marcadas). O que saiu da
 * tela por filtro, busca ou página não conta: a ação em lote nunca pega uma linha que a pessoa não está vendo.
 */
export function useRowSelection(visibleIds: readonly string[]): RowSelection {
  const [marked, setMarked] = useState<ReadonlySet<string>>(new Set());

  return useMemo(() => {
    const selected = visibleIds.filter((id) => marked.has(id));
    const page = selected.length === 0 ? "none" : selected.length === visibleIds.length ? "all" : "some";
    return {
      selected,
      page,
      has: (id) => marked.has(id),
      // Parte sempre do que está à vista: marca antiga de outra página não volta por trás.
      toggle: (id) =>
        setMarked(new Set(marked.has(id) ? selected.filter((other) => other !== id) : [...selected, id])),
      togglePage: () => setMarked(new Set(page === "all" ? [] : visibleIds)),
      clear: () => setMarked(new Set()),
    };
  }, [marked, visibleIds]);
}
