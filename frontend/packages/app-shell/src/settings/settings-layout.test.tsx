import { screen, within } from "@testing-library/react";
import { BellIcon, TagsIcon, UserRoundIcon, WorkflowIcon } from "lucide-react";
import { describe, expect, it, vi } from "vitest";
import { renderScreen } from "@foundation/app-shell/test/render";
import { SettingsLayout } from "./settings-layout";

describe("configurações", () => {
  it("o menu mostra os grupos, marca a página aberta e esconde o que a pessoa não pode ver", async () => {
    renderScreen(
      <SettingsLayout
        groups={[
          {
            title: "Você",
            links: [
              { title: "Conta", to: "/", icon: UserRoundIcon },
              { title: "Avisos", to: "/settings/notifications", icon: BellIcon },
            ],
          },
          {
            title: "Empresa",
            links: [
              { title: "Fluxos", to: "/settings/flows", icon: WorkflowIcon },
              { title: "Etiquetas", to: "/settings/labels", icon: TagsIcon, visible: false },
            ],
          },
          { title: "Vazio", links: [{ title: "Nada", to: "/nada", icon: TagsIcon, visible: false }] },
        ]}
      />,
    );

    const menu = await screen.findByRole("navigation", { name: "Configurações" });
    expect(within(menu).getByRole("link", { name: "Conta" })).toHaveAttribute("aria-current", "page");
    expect(within(menu).getByRole("link", { name: "Avisos" })).not.toHaveAttribute("aria-current");
    expect(within(menu).getByRole("link", { name: "Fluxos" })).toBeInTheDocument();
    expect(within(menu).queryByRole("link", { name: "Etiquetas" })).not.toBeInTheDocument();
    expect(within(menu).queryByText("Vazio")).not.toBeInTheDocument();
  });

  it("a faixa rola até a página aberta quando ela está fora da vista", async () => {
    // A faixa mede 300 px e o item aberto está em 900: o meio dele vai para o meio da faixa.
    vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) {
      return this.hasAttribute("data-current") ? new DOMRect(900, 0, 100, 40) : new DOMRect(0, 0, 300, 50);
    });
    renderScreen(
      <SettingsLayout
        groups={[
          {
            title: "Empresa",
            links: [
              { title: "Fluxos", to: "/settings/flows", icon: WorkflowIcon },
              { title: "Auditoria", to: "/", icon: TagsIcon },
            ],
          },
        ]}
      />,
    );

    const menu = await screen.findByRole("navigation", { name: "Configurações" });
    expect(menu.scrollLeft).toBe(800);
    vi.restoreAllMocks();
  });
});
