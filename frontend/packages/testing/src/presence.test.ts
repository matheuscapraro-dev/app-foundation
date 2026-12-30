import { setupServer } from "msw/node";
import { afterAll, beforeAll, expect, it } from "vitest";
import { presenceHandlers, type PresenceState } from "@foundation/testing/presence";

const state: PresenceState = { me: { id: "ana" } };
const server = setupServer(...presenceHandlers(state));
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterAll(() => server.close());

const call = (method: string) => fetch("http://localhost/api/v1/presence/Order/7", { method });

it("a presença de mentira diz quem está, aceita a saída e exige sessão", async () => {
  expect(await (await call("PUT")).json()).toMatchObject({ people: [], refreshSeconds: 20 });
  state.presentUserIds = ["bia"];
  expect(await (await call("PUT")).json()).toMatchObject({ people: [{ userId: "bia" }] });
  expect((await call("DELETE")).status).toBe(204);
  state.me = null;
  expect((await call("PUT")).status).toBe(401);
});
