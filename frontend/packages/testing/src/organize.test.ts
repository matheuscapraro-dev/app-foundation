import { setupServer } from "msw/node";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { helpHandlers, viewHandlers, type HelpState, type ViewsState } from "./help";
import { emptyLabelCatalog, labelHandlers, type LabelsState } from "./labels";

const state: LabelsState & HelpState & ViewsState = {
  me: { id: "1" },
  labelCatalog: emptyLabelCatalog([{ id: "task", name: "Tarefas" }]),
  setupSteps: [
    {
      id: "labels",
      scope: "Company",
      title: "Etiquetas",
      description: "",
      href: "/",
      done: true,
      canDo: false,
    },
    { id: "mine", scope: "Personal", title: "Seu", description: "", href: "/", done: false, canDo: false },
  ],
  helpState: { setupCardDismissed: false, lastSeenNews: "2026-10-20" },
  savedViews: [],
};

const server = setupServer(...labelHandlers(state), ...helpHandlers(state), ...viewHandlers(state));
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterAll(() => server.close());

const call = (method: string, path: string, body?: unknown) =>
  fetch(`http://localhost${path}`, {
    method,
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

describe("etiquetas, ajuda e visões de mentira", () => {
  it("cria etiquetas sem repetir o nome (nem com acento)", async () => {
    expect((await call("POST", "/api/v1/labels", { name: "Urgênte", color: "Red" })).status).toBe(200);
    expect((await call("POST", "/api/v1/labels", { name: "urgente", color: "Blue" })).status).toBe(400);
    expect(state.labelCatalog.labels.map((label) => label.name)).toEqual(["Urgênte"]);
  });

  it("mostra só os passos que a pessoa vê e a novidade nunca volta para trás", async () => {
    const setup = (await (await call("GET", "/api/v1/help/setup")).json()) as { total: number; done: number };
    expect(setup).toMatchObject({ total: 1, done: 1 });
    await call("PUT", "/api/v1/help/state", { lastSeenNews: "2026-10-01" });
    expect(state.helpState.lastSeenNews).toBe("2026-10-20");
  });

  it("recusa a visão da equipe sem a permissão", async () => {
    const body = { board: "tasks", name: "Atrasadas", query: "?late=true", shared: true };
    expect((await call("POST", "/api/v1/saved-views", body)).status).toBe(403);
    expect((await call("POST", "/api/v1/saved-views", { ...body, shared: false })).status).toBe(200);
    expect(state.savedViews).toMatchObject([{ query: "late=true", mine: true }]);
  });
});
