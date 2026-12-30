import { setupServer } from "msw/node";
import { afterAll, afterEach, beforeAll, describe, expect, it } from "vitest";
import {
  defaultNotificationPreferences,
  exampleNotice,
  notificationHandlers,
  type NotificationsState,
} from "./notifications";

const state: NotificationsState = {
  me: { id: "11111111-1111-1111-1111-111111111111" },
  notifications: [],
  notificationPreferences: defaultNotificationPreferences(["assignment"], ["email", "sms"]),
};

const server = setupServer(...notificationHandlers(state));

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => {
  state.me = { id: "11111111-1111-1111-1111-111111111111" };
  state.notifications = [];
  state.notificationPreferences = defaultNotificationPreferences(["assignment"], ["email", "sms"]);
});
afterAll(() => server.close());

const call = (method: string, path: string, body?: unknown) =>
  fetch(`http://localhost${path}`, {
    method,
    headers: body === undefined ? undefined : { "content-type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

const notice = (topic: string, target: string) =>
  exampleNotice({ kind: `${topic}.kind`, topic, target, title: "Algo para você", path: "/" });

describe("avisos na API de mentira", () => {
  it("o resumo conta os não lidos por tópico, e ler pelo alvo tira do resumo", async () => {
    state.notifications = [notice("assignment", "app/task/1"), notice("assignment", "app/task/2")];

    expect(await (await call("GET", "/api/v1/notifications/summary")).json()).toEqual({
      unread: 2,
      unseen: 2,
      unreadByTopic: { assignment: 2 },
    });

    expect((await call("POST", "/api/v1/notifications/read", { target: "app/task/1" })).status).toBe(204);
    const summary = (await (await call("GET", "/api/v1/notifications/summary")).json()) as { unread: number };
    expect(summary.unread).toBe(1);
  });

  it("a lista pagina pelo cursor e arquivar tira da lista principal", async () => {
    state.notifications = Array.from({ length: 3 }, (_, index) => notice("assignment", `app/task/${index}`));

    const first = (await (await call("GET", "/api/v1/notifications?limit=2")).json()) as {
      items: unknown[];
      nextCursor: string | null;
    };
    expect(first.items).toHaveLength(2);
    expect(first.nextCursor).toBe("2");

    await call("POST", `/api/v1/notifications/${state.notifications[0]!.id}/archive`);
    const page = (await (await call("GET", "/api/v1/notifications")).json()) as { items: unknown[] };
    expect(page.items).toHaveLength(2);
  });

  it("as preferências mudam só o canal pedido", async () => {
    const response = await call("PUT", "/api/v1/notifications/preferences", {
      topics: [{ topic: "assignment", channels: { email: false } }],
    });

    expect(await response.json()).toEqual({
      topics: [{ topic: "assignment", channels: { email: false, sms: true } }],
    });
  });

  it("sem sessão, tudo responde 401", async () => {
    state.me = null;

    expect((await call("GET", "/api/v1/notifications/summary")).status).toBe(401);
  });
});
