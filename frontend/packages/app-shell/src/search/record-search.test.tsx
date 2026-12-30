import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ClipboardListIcon } from "lucide-react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import * as navigation from "@foundation/app-shell/lib/navigation";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { CommandPalette } from "@foundation/app-shell/palette/command-palette";
import {
  goToSection,
  otherAppsSearchSection,
  recordSearchSection,
} from "@foundation/app-shell/palette/sections";
import { setPaletteOpen } from "@foundation/app-shell/palette/store";
import { readRecentRecords } from "./recent-records";

const SEARCH = "GET /api/v1/records/search";
const scope = `fabrica:${someone.tenant.id}`;
const records = recordSearchSection({ app: "fabrica", icons: { order: ClipboardListIcon } });

const answer = (app: string, title: string, url = "https://outro.test/orders/o6") => ({
  app,
  available: true,
  groups: [
    {
      kind: "order",
      label: "Pedido",
      hits: [{ id: "o6", title, subtitle: "Acme · Em produção", path: "/orders/o6", url }],
    },
  ],
});
const nothing = { app: "Fábrica", available: true, groups: [] };

const ecosystemApp = (id: string, name: string, extra: object = {}) => ({
  id,
  name,
  description: "",
  url: `https://${id}.test`,
  group: "apps",
  current: false,
  ...extra,
});

const openPalette = async (user: ReturnType<typeof userEvent.setup>) => {
  await user.keyboard("{Control>}k{/Control}");
  return screen.findByRole("combobox");
};

// A paleta é uma só no app: a prova anterior pode tê-la deixado aberta.
beforeEach(() => {
  localStorage.clear();
  setPaletteOpen(false);
});

describe("busca de registros pela paleta", () => {
  it("acha pelo código a partir de duas letras, numa busca por pausa, e abre o registro", async () => {
    const calls = fakeApi({ [SEARCH]: answer("Fábrica", "PED-0006 · Eixo do redutor") });
    const user = userEvent.setup();
    const { router } = renderScreen(<CommandPalette sections={[records]} />, { me: someone });

    await user.type(await openPalette(user), "P");
    expect(calls).toHaveLength(0);

    await user.type(screen.getByRole("combobox"), "ED-0006");
    const option = await screen.findByRole("option", { name: /PED-0006/ });
    expect(option).toHaveTextContent("Acme · Em produção");
    expect(option).toHaveTextContent("Pedido");
    expect(screen.queryByText("Nada encontrado.")).not.toBeInTheDocument();
    expect(calls).toHaveLength(1);

    await user.click(option);
    await waitFor(() => expect(router.state.location.pathname).toBe("/orders/o6"));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });

  it.each([
    ["nada achado", nothing],
    ["a busca fora do ar", () => ({ status: 500, body: {} })],
  ])("com %s, a seção some e a paleta diz que não encontrou", async (_, reply) => {
    fakeApi({ [SEARCH]: reply });
    const user = userEvent.setup();
    renderScreen(<CommandPalette sections={[records]} />, { me: someone });

    await user.type(await openPalette(user), "zzz");

    expect(await screen.findByText("Nada encontrado.")).toBeInTheDocument();
    expect(screen.queryByText("Registros")).not.toBeInTheDocument();
  });

  it("com o campo vazio, mostra os abertos há pouco, só deste app e desta empresa", async () => {
    fakeApi({ [SEARCH]: answer("Fábrica", "PED-0006 · Eixo do redutor") });
    const user = userEvent.setup();
    const sections = [goToSection({ main: [], secondary: [] }), records];
    const view = renderScreen(<CommandPalette sections={sections} />, { me: someone });

    await user.type(await openPalette(user), "eixo");
    await user.click(await screen.findByRole("option", { name: /PED-0006/ }));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());

    expect(readRecentRecords(scope)).toEqual([
      {
        kind: "order",
        label: "Pedido",
        id: "o6",
        title: "PED-0006 · Eixo do redutor",
        subtitle: "Acme · Em produção",
        path: "/orders/o6",
      },
    ]);
    expect(readRecentRecords("outro:x")).toEqual([]);
    view.unmount();

    renderScreen(<CommandPalette sections={sections} />, { me: someone });
    await openPalette(user);
    expect(await screen.findByText("Abertos há pouco")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: /PED-0006/ })).toHaveTextContent("Pedido");
  });

  it("valor estragado no navegador conta como lista vazia", () => {
    localStorage.setItem(`foundation:recent-records:${scope}`, "{não é json");
    expect(readRecentRecords(scope)).toEqual([]);
    localStorage.setItem(`foundation:recent-records:${scope}`, JSON.stringify([{ kind: "order" }, 7]));
    expect(readRecentRecords(scope)).toEqual([]);
  });
});

describe("busca nos outros apps pela paleta", () => {
  const apps = {
    apps: [
      ecosystemApp("fabrica", "Fábrica", { current: true }),
      ecosystemApp("quotes", "Orçamentos"),
      ecosystemApp("tasks", "Tarefas"),
      ecosystemApp("hub", "Central", { group: "platform" }),
    ],
  };

  it("pergunta só aos apps que a pessoa abre, diz de qual veio e leva até lá", async () => {
    const leave = vi.spyOn(navigation, "leaveApp").mockImplementation(() => {});
    const calls = fakeApi({
      "GET /api/v1/auth/apps": apps,
      [SEARCH]: nothing,
      [`${SEARCH}/quotes`]: answer("Orçamentos", "ACME63 · Eixo", "https://quotes.test/quotes/q1"),
      [`${SEARCH}/tasks`]: { app: "tasks", available: false, groups: [] },
    });
    const user = userEvent.setup();
    renderScreen(<CommandPalette sections={[records, otherAppsSearchSection]} />, { me: someone });

    await user.type(await openPalette(user), "acme");

    const option = await screen.findByRole("option", { name: /ACME63/ });
    expect(option).toHaveTextContent("Pedido · Orçamentos");
    expect(screen.getByText("Em outros apps")).toBeInTheDocument();
    expect(calls.map((call) => call.route).sort()).toEqual([
      "GET /api/v1/auth/apps",
      SEARCH,
      `${SEARCH}/quotes`,
      `${SEARCH}/tasks`,
    ]);

    await user.click(option);
    expect(leave).toHaveBeenCalledExactlyOnceWith("https://quotes.test/quotes/q1");
  });

  it("um app fora do ar não esconde o que os outros acharam", async () => {
    fakeApi({
      "GET /api/v1/auth/apps": apps,
      [`${SEARCH}/quotes`]: () => ({ status: 503, body: {} }),
      [`${SEARCH}/tasks`]: answer("Tarefas", "T-7 · Ligar"),
    });
    const user = userEvent.setup();
    renderScreen(<CommandPalette sections={[otherAppsSearchSection]} />, { me: someone });

    await user.type(await openPalette(user), "ligar");

    expect(await screen.findByRole("option", { name: /T-7/ })).toHaveTextContent("Pedido · Tarefas");
    expect(screen.queryByText("Nada encontrado.")).not.toBeInTheDocument();
  });
});
