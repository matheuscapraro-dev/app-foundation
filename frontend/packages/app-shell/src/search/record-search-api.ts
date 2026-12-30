// A busca de registros (Foundation.RecordSearch): GET /api/v1/records/search acha os deste app, e
// /api/v1/records/search/{app} pergunta a outro app em nome de quem está logado.
import { queryOptions } from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";

export type RecordHit = {
  id: string;
  /** O que identifica o registro: o código e o nome ("PED-0006 · Eixo do redutor"). */
  title: string;
  /** Uma linha de contexto: o cliente, a situação. */
  subtitle?: string | null;
  /** O caminho no front do app que respondeu. */
  path: string;
  /** O endereço inteiro, para abrir a partir de outro app. */
  url: string;
};

export type RecordGroup = { kind: string; label: string; hits: RecordHit[] };

export type RecordSearchResult = {
  /** O nome do app que respondeu. */
  app: string;
  /** Falso quando o outro app não respondeu, não tem busca ou a pessoa não entra nele. */
  available: boolean;
  groups: RecordGroup[];
};

/** Um código curto já diz muito ("63", "P-7"): a busca sai com duas letras. */
export const MIN_RECORD_SEARCH_LENGTH = 2;

/** O limite do servidor: texto maior (um parágrafo colado) não é busca de registro. */
const MAX_RECORD_SEARCH_LENGTH = 100;

/** Os registros que casam com o texto: deste app, ou do `app` dado (o id dele no ecossistema). */
export function recordSearchOptions(text: string, { app, limit = 5 }: { app?: string; limit?: number } = {}) {
  const typed = text.trim();
  return queryOptions({
    queryKey: ["record-search", app ?? "", typed, limit] as const,
    queryFn: ({ signal }) => {
      const params = new URLSearchParams({ q: typed, limit: String(limit) });
      const path = app ? `/${encodeURIComponent(app)}` : "";
      return apiRequest<RecordSearchResult>("GET", `/api/v1/records/search${path}?${params}`, { signal });
    },
    enabled: typed.length >= MIN_RECORD_SEARCH_LENGTH && typed.length <= MAX_RECORD_SEARCH_LENGTH,
    staleTime: 30_000,
    retry: false,
    // A busca é um a mais na paleta: a falha não vira aviso na tela.
    meta: { silent: true },
  });
}
