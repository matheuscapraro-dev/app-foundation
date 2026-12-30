// A busca no conteúdo escrito do app (Foundation.Search, rota GET /api/v1/search): notas, mensagens,
// comentários, por palavras e por significado, só nos tipos que quem está logado pode ver.
import { queryOptions } from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";

/** Um trecho achado: de onde vem (`kind`), um pedaço do texto em volta do que casou e para onde leva. */
export type SearchHit = {
  kind: string;
  sourceId: string;
  title: string;
  snippet: string;
  occurredAt: string;
  /** O caminho no front do app; nulo quando o trecho não abre em lugar nenhum. */
  path: string | null;
  /** As referências `app/tipo/id` dos registros ligados. */
  links: string[];
  score: number;
};

export type SearchResponse = { items: SearchHit[] };

/** Menos que isso, a busca não sai: duas letras casam com quase tudo. */
export const MIN_SEARCH_LENGTH = 3;

export const searchKeys = {
  all: ["search"] as const,
  query: (text: string, kinds: readonly string[], limit: number) => ["search", text, kinds, limit] as const,
};

/** A busca de um texto, opcionalmente só em alguns tipos. Fica em cache por pouco tempo: o índice muda. */
export function contentSearchOptions(
  text: string,
  { kinds = [], limit = 8 }: { kinds?: readonly string[]; limit?: number } = {},
) {
  const query = text.trim();
  return queryOptions({
    queryKey: searchKeys.query(query, kinds, limit),
    queryFn: ({ signal }) => {
      const params = new URLSearchParams({ q: query, limit: String(limit) });
      for (const kind of kinds) params.append("kind", kind);
      return apiRequest<SearchResponse>("GET", `/api/v1/search?${params.toString()}`, { signal });
    },
    enabled: query.length >= MIN_SEARCH_LENGTH,
    staleTime: 30_000,
    // Sem permissão para nenhum tipo (403) ou busca inválida: não adianta tentar de novo.
    retry: false,
  });
}
