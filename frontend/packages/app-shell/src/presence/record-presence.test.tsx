import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeApi, renderScreen } from "@foundation/app-shell/test/render";
import { RecordPresence } from "./record-presence";

const since = "2026-12-29T10:00:00Z";
const TEAM = ["Bia Lima", "Caio Reis", "Duda Melo"].map((name, index) => ({ id: `u${index}`, name }));

const open = (ids: string[], routes = {}) =>
  fakeApi({
    "PUT /api/v1/presence/Order/7": { people: ids.map((userId) => ({ userId, since })), refreshSeconds: 20 },
    "DELETE /api/v1/presence/Order/7": () => ({}),
    "GET /api/v1/team": TEAM,
    ...routes,
  });

describe("quem mais está com o registro aberto", () => {
  it.each([
    [["u0"], "Bia também está aqui"],
    [["u0", "u1"], "Bia e Caio também estão aqui"],
    [["u0", "u1", "u2"], "Bia, Caio e mais 1 também estão aqui"],
    [["quem-saiu"], "Alguém da equipe também está aqui"],
  ])("diz os nomes de %j", async (ids, text) => {
    open(ids);
    renderScreen(<RecordPresence type="Order" id="7" />);
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it("sozinho no registro, não mostra nada nem busca a equipe, e avisa ao sair", async () => {
    const calls = open([]);
    const view = renderScreen(<RecordPresence type="Order" id="7" />);
    await waitFor(() => expect(calls.map((call) => call.route)).toContain("PUT /api/v1/presence/Order/7"));
    expect(screen.queryByText(/também/)).not.toBeInTheDocument();
    expect(calls.map((call) => call.route)).not.toContain("GET /api/v1/team");

    view.unmount();
    await waitFor(() => expect(calls.at(-1)?.route).toBe("DELETE /api/v1/presence/Order/7"));
  });

  it("num app que ainda não tem a presença, some e para de perguntar", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const calls = open([], { "PUT /api/v1/presence/Order/7": () => ({ status: 404, body: {} }) });
    renderScreen(<RecordPresence type="Order" id="7" />);
    await waitFor(() => expect(calls).toHaveLength(1));
    await vi.advanceTimersByTimeAsync(60_000);
    expect(calls).toHaveLength(1);
    vi.useRealTimers();
  });
});
