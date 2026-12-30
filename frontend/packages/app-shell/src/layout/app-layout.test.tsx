import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HouseIcon, InboxIcon, SettingsIcon, UsersRoundIcon } from "lucide-react";
import { describe, expect, it } from "vitest";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { SettingsLayout } from "../settings/settings-layout";
import { AppLayout } from "./app-layout";
import type { Navigation } from "./navigation";

const navigation: Navigation = {
  main: [
    { title: "Início", to: "/", icon: HouseIcon },
    { title: "Pedidos", to: "/orders", icon: InboxIcon, permission: "orders:read" },
  ],
  secondary: [
    { title: "Equipe", to: "/team", icon: UsersRoundIcon, permission: "users:manage" },
    { title: "Configurações", to: "/settings", icon: SettingsIcon },
  ],
};

describe("área logada", () => {
  it("mostra só os destinos que a pessoa pode ver, o título do destino atual e os números do menu", async () => {
    fakeApi({ "GET /api/v1/auth/options": { provider: "foundation", name: "provedor de identidade" } });

    renderScreen(
      <AppLayout
        me={{ ...someone, permissions: ["orders:read"] }}
        navigation={navigation}
        brandName="App de Prova"
        brandMark={<span>marca</span>}
        badges={{ "/orders": 120 }}
        headerActions={<button type="button">Buscar</button>}
      >
        <p>tela da vez</p>
      </AppLayout>,
    );

    const sidebar = within(
      await screen
        .findByText("Oficina Norte")
        .then((name) => name.closest("[data-sidebar=sidebar]") as HTMLElement),
    );
    expect(sidebar.getByRole("link", { name: /Pedidos/ })).toHaveAttribute("href", "/orders");
    expect(sidebar.queryByRole("link", { name: /Equipe/ })).toBeNull();
    expect(sidebar.getByRole("link", { name: /Configurações/ })).toBeInTheDocument();
    expect(sidebar.getByLabelText("120 não lidas")).toHaveTextContent("99+");

    const header = screen.getByRole("banner");
    expect(within(header).getByText("Início")).toBeInTheDocument();
    expect(within(header).getByRole("button", { name: "Buscar" })).toBeInTheDocument();
    expect(screen.getByText("tela da vez")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Conta de Ana Dona" })).toBeInTheDocument();
  });

  it("nas configurações, a barra lateral vira o menu delas, com Voltar, e não há uma segunda barra", async () => {
    fakeApi({ "GET /api/v1/auth/options": { provider: "foundation", name: "provedor de identidade" } });

    renderScreen(
      <AppLayout
        me={{ ...someone, permissions: ["orders:read"] }}
        navigation={navigation}
        brandName="App de Prova"
        brandMark={<span>marca</span>}
      >
        <SettingsLayout
          groups={[
            { title: "Você", links: [{ title: "Conta", to: "/", icon: UsersRoundIcon }] },
            {
              title: "Empresa",
              links: [
                { title: "Fluxos", to: "/settings/flows", icon: InboxIcon },
                { title: "Escondido", to: "/settings/hidden", icon: InboxIcon, visible: false },
              ],
            },
          ]}
        />
      </AppLayout>,
    );

    const sidebar = within(
      await screen
        .findByRole("link", { name: "Voltar" })
        .then((link) => link.closest("[data-sidebar=sidebar]") as HTMLElement),
    );
    expect(sidebar.getByRole("link", { name: "Conta" })).toHaveAttribute("aria-current", "page");
    expect(sidebar.getByRole("link", { name: "Fluxos" })).toBeInTheDocument();
    expect(sidebar.queryByRole("link", { name: "Escondido" })).toBeNull();
    expect(sidebar.queryByRole("link", { name: /Pedidos/ })).toBeNull();
    expect(screen.queryByRole("navigation", { name: "Configurações" })).toBeNull();
  });

  const layout = (
    <AppLayout me={someone} navigation={navigation} brandName="App de Prova" brandMark={<span>marca</span>}>
      <p>tela da vez</p>
    </AppLayout>
  );
  const openSwitcher = async () => {
    await userEvent.click(await screen.findByRole("button", { name: /Trocar de app/ }));
    return within(await screen.findByRole("menu"));
  };

  it("troca de app pelo topo da barra: os outros apps da pessoa, o que é de quem cuida da plataforma e a página inicial", async () => {
    const calls = fakeApi({
      "GET /api/v1/auth/options": {
        provider: "foundation",
        name: "provedor de identidade",
        homeUrl: "https://id.exemplo.test/",
      },
      "GET /api/v1/auth/apps": {
        apps: [
          {
            id: "vendas",
            name: "Vendas",
            description: "Funil de vendas",
            url: "https://vendas.exemplo.test/",
            group: "apps",
            current: false,
          },
          {
            id: "prova",
            name: "App de Prova",
            description: "Este app",
            url: "https://prova.exemplo.test/",
            group: "apps",
            current: true,
          },
          {
            id: "grafana",
            name: "Grafana",
            description: "Logs e métricas",
            url: "https://grafana.exemplo.test/",
            group: "admin",
            current: false,
          },
        ],
      },
    });
    renderScreen(layout);

    // Sem chegar perto do menu, a lista nem é pedida.
    await screen.findByRole("button", { name: /Trocar de app/ });
    expect(calls.some((call) => call.route === "GET /api/v1/auth/apps")).toBe(false);

    const menu = await openSwitcher();
    expect(await menu.findByRole("menuitem", { name: /Vendas/ })).toHaveAttribute(
      "href",
      "https://vendas.exemplo.test/",
    );
    expect(menu.getByText("Funil de vendas")).toBeInTheDocument();
    // Este app aparece uma vez só, marcado, e leva ao começo dele.
    const here = menu.getAllByRole("menuitem", { name: /App de Prova/ });
    expect(here).toHaveLength(1);
    expect(here[0]).toHaveAttribute("href", "/");
    expect(here[0]).toHaveTextContent("você está aqui");
    expect(menu.getByText("Administração")).toBeInTheDocument();
    expect(menu.getByRole("menuitem", { name: /Grafana/ })).toHaveAttribute(
      "href",
      "https://grafana.exemplo.test/",
    );
    expect(menu.getByRole("menuitem", { name: "Todos os apps" })).toHaveAttribute(
      "href",
      "https://id.exemplo.test/",
    );
  });

  it("sem a lista (API antiga ou provedor de identidade fora), o menu fica com este app e a página inicial, sem erro na tela", async () => {
    fakeApi({
      "GET /api/v1/auth/options": {
        provider: "foundation",
        name: "provedor de identidade",
        homeUrl: "https://id.exemplo.test/",
      },
      "GET /api/v1/auth/apps": () => ({ status: 404, body: { title: "Não encontrado" } }),
    });
    renderScreen(layout);

    const menu = await openSwitcher();
    expect(await menu.findByRole("menuitem", { name: "Todos os apps" })).toBeInTheDocument();
    await screen.findByRole("menuitem", { name: /App de Prova/ });
    expect(menu.queryByRole("status")).toBeNull();
    expect(menu.getAllByRole("menuitem")).toHaveLength(2);
    expect(menu.queryByText("Administração")).toBeNull();
  });

  it("reabre com a lista que já tem, sem pedir de novo nem mostrar que está carregando", async () => {
    const calls = fakeApi({
      "GET /api/v1/auth/options": { provider: "foundation", name: "provedor de identidade" },
      "GET /api/v1/auth/apps": {
        apps: [
          {
            id: "vendas",
            name: "Vendas",
            description: "Funil de vendas, do primeiro contato ao pedido fechado",
            url: "https://vendas.exemplo.test/",
            group: "apps",
            current: false,
          },
        ],
      },
    });
    renderScreen(layout);

    const first = await openSwitcher();
    await first.findByRole("menuitem", { name: /Vendas/ });
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByRole("menu")).toBeNull());

    const again = await openSwitcher();
    expect(again.getByRole("menuitem", { name: /Vendas/ })).toBeInTheDocument();
    expect(again.queryByRole("status")).toBeNull();
    expect(calls.filter((call) => call.route === "GET /api/v1/auth/apps")).toHaveLength(1);
  });
});
