import { setupServer } from "msw/node";
import { afterAll, afterEach, beforeAll, describe, expect, it } from "vitest";
import { exampleNote, noteHandlers, type NotesState } from "./notes";

const ANA = { id: "11111111-1111-1111-1111-111111111111", name: "Ana" };
const BIA = { id: "22222222-2222-2222-2222-222222222222", name: "Bia", email: "bia@exemplo.test" };

const state: NotesState = { me: ANA, notes: [], mentionable: [BIA] };

const server = setupServer(...noteHandlers(state));

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => {
  state.me = ANA;
  state.notes = [];
  state.readOnlyTargets = undefined;
});
afterAll(() => server.close());

const call = (method: string, path: string, body?: unknown) =>
  fetch(`http://localhost${path}`, {
    method,
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

describe("notas de mentira", () => {
  it("escreve no alvo com o nome de quem foi marcado e lista as fixadas primeiro", async () => {
    state.notes.push(
      exampleNote({
        target: "tasks/task/1",
        body: "fixada",
        pinned: true,
        createdAt: "2026-01-01T00:00:00Z",
      }),
    );

    const written = await call("POST", "/api/v1/notes", { target: "tasks/task/1", body: `oi <@${BIA.id}>` });
    expect(written.status).toBe(200);
    expect(((await written.json()) as { mentioned: unknown }).mentioned).toEqual([
      { id: BIA.id, name: "Bia" },
    ]);

    const list = (await (await call("GET", "/api/v1/notes?target=tasks%2Ftask%2F1")).json()) as {
      items: { body: string }[];
      canWrite: boolean;
    };
    expect(list.items.map((note) => note.body)).toEqual(["fixada", `oi <@${BIA.id}>`]);
    expect(list.canWrite).toBe(true);
  });

  it("recusa escrever no alvo só de leitura e sem sessão", async () => {
    state.readOnlyTargets = ["tasks/task/2"];
    expect((await call("POST", "/api/v1/notes", { target: "tasks/task/2", body: "a" })).status).toBe(403);

    state.me = null;
    expect((await call("GET", "/api/v1/notes?target=tasks%2Ftask%2F1")).status).toBe(401);
  });

  it("dá um link de envio que aceita os bytes", async () => {
    const started = (await (
      await call("POST", "/api/v1/notes/uploads", { target: "tasks/task/1" })
    ).json()) as {
      upload: { url: string; method: string };
    };
    expect((await fetch(started.upload.url, { method: started.upload.method, body: "x" })).status).toBe(204);
  });
});
