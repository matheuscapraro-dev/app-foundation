import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { PREFERENCES_KEY } from "@/features/preferences/preferences";
import { AGENT } from "@/test/data";
import { findScreenTitle, renderApp } from "@/test/render";
import { backend } from "@/test/server";

describe("casca do app", () => {
  it("mostra a empresa, o menu e marca a tela atual", async () => {
    renderApp("/settings");
    await findScreenTitle("Conta");

    // Nas configurações, a barra lateral vira o menu delas (com Voltar) e o cabeçalho diz a página.
    expect(await screen.findByRole("link", { name: "Voltar" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Início" })).not.toBeInTheDocument();
    expect(within(screen.getByRole("banner")).getByText("Configurações")).toBeInTheDocument();
    expect(within(screen.getByRole("banner")).getByText("Conta")).toBeInTheDocument();
    // O topo da barra diz a empresa e o app, e abre o menu de troca de app (casca 0.13).
    expect(screen.getByRole("button", { name: /Trocar de app.*TemplateApp/ })).toHaveTextContent(
      "Foundation",
    );
  });

  it("o início cumprimenta quem entrou e diz de que empresa é", async () => {
    renderApp("/");

    expect(await findScreenTitle("Olá, Ana")).toBeInTheDocument();
    expect(screen.getByText("Este é o início de Foundation.")).toBeInTheDocument();
    expect(screen.getByText("Tudo pronto para começar")).toBeInTheDocument();
  });

  it("esconde do menu o que a pessoa não pode acessar", async () => {
    backend.me = AGENT;
    renderApp("/");
    await findScreenTitle(/Olá, Bia/);

    expect(screen.getByRole("link", { name: "Início" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Equipe" })).not.toBeInTheDocument();
  });
});

describe("no celular", () => {
  beforeEach(() => {
    window.innerWidth = 390;
  });

  it("navega pela barra de baixo, e o 'Mais' abre o menu completo, que fecha ao escolher", async () => {
    const app = renderApp("/");
    await findScreenTitle(/Olá, Ana/);

    const bar = screen.getByRole("navigation", { name: "Navegação principal" });
    expect(within(bar).getByRole("link", { name: "Início" })).toHaveAttribute("aria-current", "page");
    // Os destinos secundários não estão na barra: moram no menu.
    expect(screen.queryByRole("link", { name: "Equipe" })).not.toBeInTheDocument();
    // No celular o cabeçalho não tem o botão do menu: a barra de baixo faz esse papel.
    expect(screen.queryByRole("button", { name: "Abrir ou recolher o menu" })).not.toBeInTheDocument();

    await app.user.click(within(bar).getByRole("button", { name: "Mais" }));
    const menu = await screen.findByRole("dialog", { name: "Menu" });
    await app.user.click(within(menu).getByRole("link", { name: "Equipe" }));

    expect(await findScreenTitle("Equipe")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Menu" })).not.toBeInTheDocument());
    expect(within(bar).getByRole("button", { name: "Mais" })).toHaveAttribute("aria-expanded", "false");
  });
});

describe("aparência", () => {
  const storedPreferences = () =>
    JSON.parse(localStorage.getItem(PREFERENCES_KEY) ?? "{}") as Record<string, string>;

  it("busca no que a equipe escreveu pela paleta e abre o registro", async () => {
    backend.searchHits = [
      {
        kind: "note",
        sourceId: "n1",
        title: "Nota sobre a configuração",
        snippet: "O cliente pediu orçamento das licenças.",
        occurredAt: "2026-10-26T10:00:00Z",
        path: "/settings?note=n1",
        links: [],
        score: 0.03,
      },
    ];
    const app = renderApp("/");
    await findScreenTitle(/Olá, Ana/);

    await app.user.keyboard("{Control>}k{/Control}");
    await app.user.type(await screen.findByRole("combobox"), "orcamento");
    await app.user.click(await screen.findByRole("option", { name: /Nota sobre a configuração/ }));

    await findScreenTitle("Conta");
  });

  it("alterna o tema pelo cabeçalho, aplica no documento e guarda no aparelho", async () => {
    const app = renderApp("/");
    await findScreenTitle(/Olá, Ana/);
    expect(document.documentElement).not.toHaveClass("dark");

    await app.user.click(screen.getByRole("button", { name: "Alternar entre tema claro e escuro" }));

    expect(document.documentElement).toHaveClass("dark");
    expect(document.documentElement.style.colorScheme).toBe("dark");
    expect(storedPreferences().theme).toBe("dark");
  });

  it("escolhe tema, cores e densidade nas configurações", async () => {
    const app = renderApp("/settings/appearance");
    await findScreenTitle("Aparência");

    await app.user.click(screen.getByRole("radio", { name: /Escuro/ }));
    await app.user.click(screen.getByRole("radio", { name: /Foundation/ }));
    await app.user.click(screen.getByRole("radio", { name: /Compacta/ }));

    expect(document.documentElement).toHaveClass("dark");
    expect(document.documentElement).toHaveAttribute("data-theme", "foundation");
    expect(document.documentElement).toHaveAttribute("data-density", "compact");
    expect(storedPreferences()).toEqual({ v: 3, theme: "dark", palette: "foundation", density: "compact" });

    await app.user.click(screen.getByRole("radio", { name: /Padrão/ }));
    await app.user.click(screen.getByRole("radio", { name: /Confortável/ }));
    expect(document.documentElement).not.toHaveAttribute("data-theme");
    expect(document.documentElement).not.toHaveAttribute("data-density");
  });

  it("começa com a preferência guardada; valor inválido cai no padrão em vez de quebrar", async () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ theme: "dark", density: "apertadíssima" }));
    const { preferences, readPreferences } = await import("@/features/preferences/preferences");
    preferences.setState(() => readPreferences());

    renderApp("/settings/appearance");
    await findScreenTitle("Aparência");

    expect(document.documentElement).toHaveClass("dark");
    expect(screen.getByRole("radio", { name: /Escuro/ })).toBeChecked();
    expect(screen.getByRole("radio", { name: /Confortável/ })).toBeChecked();
  });

  it("mostra a conta de quem está logado", async () => {
    renderApp("/settings");
    await findScreenTitle("Conta");

    expect(screen.getAllByText("ana@example.com").length).toBeGreaterThan(0);
    expect(screen.getByText("Dono")).toBeInTheDocument();
  });
});
