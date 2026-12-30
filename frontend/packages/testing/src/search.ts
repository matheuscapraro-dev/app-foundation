import { http, HttpResponse } from "msw";
import type { SearchHit } from "@foundation/app-shell/search/api";
import type { RecordHit, RecordSearchResult } from "@foundation/app-shell/search/record-search-api";
import { problem, unauthenticated } from "@foundation/testing/api";

/** Um registro que a paleta pode achar (`MapFoundationRecordSearch`). */
export type MockRecord = Omit<RecordHit, "url"> & {
  kind: string;
  /** O nome curto do tipo ("Pedido"). */
  label: string;
  /** O id do outro app em que ele está (`sample`); sem ele, é um registro deste app. */
  app?: string;
};

/**
 * O conteúdo pesquisável na API de mentira. O app passa o objeto de estado dele (com estes campos), para
 * as provas seguirem mudando `backend.searchHits` e `backend.me = null` como sempre.
 */
export interface SearchState {
  /** `null` = sem sessão (as rotas respondem 401). */
  me: unknown;
  /** Os trechos que a busca pode achar. */
  searchHits: SearchHit[];
  /** Quem está logado não pode buscar em nada (a rota responde 403). */
  searchForbidden?: boolean;
  /** Os registros que a paleta pode achar, deste app e dos outros. */
  recordHits?: MockRecord[];
}

const fold = (text: string) => text.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();

function findRecords(state: SearchState, query: URLSearchParams, app?: string): RecordSearchResult {
  const text = fold(query.get("q") ?? "").trim();
  const limit = Number(query.get("limit") ?? 5);
  const found = (state.recordHits ?? []).filter(
    (record) => record.app === app && fold(`${record.title} ${record.subtitle ?? ""}`).includes(text),
  );
  const kinds = [...new Set(found.map((record) => record.kind))];
  return {
    app: app ?? "Este app",
    available: true,
    groups: kinds.map((kind) => {
      const ofKind = found.filter((record) => record.kind === kind);
      return {
        kind,
        label: ofKind[0]!.label,
        hits: ofKind.slice(0, limit).map(({ id, title, subtitle, path }) => ({
          id,
          title,
          subtitle: subtitle ?? null,
          path,
          url: `https://${app ?? "app"}.test${path}`,
        })),
      };
    }),
  };
}

/**
 * A rota da busca da plataforma (`MapFoundationSearch`): acha os trechos cujo título ou texto têm alguma
 * palavra digitada (sem acento, de três letras ou mais), filtra por `kind` e respeita o `limit`. E as da busca de registros (`MapFoundationRecordSearch`), deste app e de outro, pelo título e pelo
 * contexto.
 */
export function searchHandlers(state: SearchState) {
  return [
    http.get("*/api/v1/records/search", ({ request }) =>
      state.me ? HttpResponse.json(findRecords(state, new URL(request.url).searchParams)) : unauthenticated(),
    ),
    http.get("*/api/v1/records/search/:app", ({ request, params }) =>
      state.me
        ? HttpResponse.json(findRecords(state, new URL(request.url).searchParams, String(params.app)))
        : unauthenticated(),
    ),
    http.get("*/api/v1/search", ({ request }) => {
      if (!state.me) return unauthenticated();
      if (state.searchForbidden) {
        return problem(403, "search.forbidden", "Você não tem permissão para buscar nesse conteúdo.");
      }

      const url = new URL(request.url);
      const words = fold(url.searchParams.get("q") ?? "")
        .split(/[^\p{L}\p{N}]+/u)
        .filter((word) => word.length >= 3);
      const kinds = url.searchParams.getAll("kind");
      const limit = Number(url.searchParams.get("limit") ?? 10);
      const items = state.searchHits
        .filter((hit) => kinds.length === 0 || kinds.includes(hit.kind))
        .filter((hit) => words.some((word) => fold(`${hit.title} ${hit.snippet}`).includes(word)))
        .slice(0, limit);
      return HttpResponse.json({ items });
    }),
  ];
}
