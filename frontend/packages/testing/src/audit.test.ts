import { setupServer } from "msw/node";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { AuditEntry } from "@foundation/app-shell/audit/types";
import { auditHandlers, exampleAuditEntry, type AuditState } from "./audit";

const state: AuditState = {
  me: { permissions: ["audit:read"] },
  auditEntries: [
    exampleAuditEntry({ id: "1", entityType: "note", entityId: "n1", rootType: "quote", rootId: "q1" }),
    exampleAuditEntry({ id: "2", entityType: "quote", entityId: "q1", entityLabel: "ACME63" }),
    exampleAuditEntry({ id: "3", entityType: "quote", entityId: "q2", operation: "Deleted" }),
  ],
};

const server = setupServer(...auditHandlers(state));
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterAll(() => server.close());

const get = (path: string) => fetch(`http://localhost/api/v1/audit/${path}`);
const trail = async (query: string) =>
  ((await (await get(`trail?${query}`)).json()) as { items: AuditEntry[] }).items.map((entry) => entry.id);

describe("auditoria de mentira", () => {
  it("traz o registro com o que pertence a ele e respeita os filtros", async () => {
    expect(await trail("entityType=quote&entityId=q1")).toEqual(["1", "2"]);
    expect(await trail("entityType=quote&entityId=q1&parts=note")).toEqual(["1"]);
    expect(await trail("operation=Deleted")).toEqual(["3"]);
    expect(await trail("search=acme")).toEqual(["2"]);
  });

  it("resume por tipo e por pessoa", async () => {
    const summary = (await (await get("summary")).json()) as {
      total: number;
      types: unknown;
      actors: unknown[];
    };
    expect(summary.total).toBe(3);
    expect(summary.types).toEqual([
      { entityType: "note", count: 1 },
      { entityType: "quote", count: 2 },
    ]);
    expect(summary.actors).toHaveLength(1);
  });

  it("sem permissão responde 403, e sem sessão 401", async () => {
    state.me = { permissions: [] };
    expect((await get("trail")).status).toBe(403);
    state.me = null;
    expect((await get("summary")).status).toBe(401);
  });
});
