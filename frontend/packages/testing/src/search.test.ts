import { setupServer } from "msw/node";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { SearchHit } from "@foundation/app-shell/search/api";
import type { RecordSearchResult } from "@foundation/app-shell/search/record-search-api";
import { searchHandlers, type SearchState } from "./search";

const hit = (kind: string, title: string, snippet: string): SearchHit => ({
  kind,
  sourceId: `${kind}-${title}`,
  title,
  snippet,
  occurredAt: "2026-10-26T10:00:00Z",
  path: "/",
  links: [],
  score: 1,
});

const state: SearchState = {
  me: { id: "1" },
  searchHits: [
    hit("note", "Nota da tarefa Piso", "Cliente pediu orçamento do piso."),
    hit("message", "Mensagem de Ana", "O orçamento chegou."),
  ],
};

const server = setupServer(...searchHandlers(state));
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterAll(() => server.close());

const search = async (query: string) => {
  const response = await fetch(`http://localhost/api/v1/search?${query}`);
  return {
    status: response.status,
    body: response.ok ? ((await response.json()) as { items: SearchHit[] }) : null,
  };
};

describe("busca de mentira", () => {
  it("acha sem acento, filtra pelo tipo e respeita o limite", async () => {
    expect((await search("q=orcamento")).body?.items).toHaveLength(2);
    expect((await search("q=orcamento&kind=message")).body?.items.map((item) => item.kind)).toEqual([
      "message",
    ]);
    expect((await search("q=orcamento&limit=1")).body?.items).toHaveLength(1);
    expect((await search("q=telhado")).body?.items).toEqual([]);
  });

  it("acha registros deste app e de outro, agrupados por tipo", async () => {
    state.recordHits = [
      {
        kind: "order",
        label: "Pedido",
        id: "1",
        title: "PED-1 · Eixo",
        subtitle: "Anodização",
        path: "/orders/1",
      },
      { kind: "quote", label: "Orçamento", id: "2", title: "ACME63", path: "/quotes/2", app: "quotes" },
    ];
    const records = async (path: string) =>
      (await (await fetch(`http://localhost/api/v1/records/search${path}`)).json()) as RecordSearchResult;

    expect((await records("?q=anodizacao")).groups).toMatchObject([{ label: "Pedido", hits: [{ id: "1" }] }]);
    expect((await records("?q=acme")).groups).toEqual([]);
    expect((await records("/quotes?q=acme")).groups).toMatchObject([
      { kind: "quote", hits: [{ url: "https://quotes.test/quotes/2" }] },
    ]);
  });

  it("sem permissão responde 403, e sem sessão 401", async () => {
    state.searchForbidden = true;
    expect((await search("q=orcamento")).status).toBe(403);
    state.me = null;
    expect((await search("q=orcamento")).status).toBe(401);
  });
});
