import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { HelpPanel } from "@foundation/app-shell/help/help-panel";
import type { HelpArticleContent, HelpEntry } from "@foundation/app-shell/help/model";
import { Tour } from "@foundation/app-shell/help/tour";

const ENTRIES: HelpEntry[] = [
  {
    id: "screens/deals",
    kind: "screens",
    title: "Oportunidades",
    summary: "O funil.",
    routes: ["/deals"],
    keywords: [],
  },
  {
    id: "tasks/move-deal",
    kind: "tasks",
    title: "Mudar a etapa",
    summary: "Arraste.",
    routes: ["/deals"],
    keywords: [],
    hasTour: true,
  },
  {
    id: "terms/stage",
    kind: "terms",
    title: "Etapa",
    summary: "Em que ponto está.",
    routes: [],
    keywords: ["fase"],
  },
  {
    id: "news/2026-10-22-help",
    kind: "news",
    title: "Ajuda nova",
    summary: "Chegou.",
    routes: [],
    keywords: [],
    date: "2026-10-22",
  },
];

const ARTICLES: Record<string, HelpArticleContent> = {
  "tasks/move-deal": {
    html: '<p>Veja a <a href="#" data-help-link="terms/stage">etapa</a> e <a href="/deals" data-app-link>abra o funil</a>.</p>',
    tour: [{ anchor: "deals.board", title: "O quadro", body: "Arraste o cartão." }],
  },
  "terms/stage": { html: "<p>Cada coluna do funil.</p>" },
};

function Harness(props: {
  onNavigate?: (href: string) => void;
  onStartTour?: () => void;
  onNewsSeen?: (date: string) => void;
}) {
  const [articleId, setArticleId] = useState<string | null>(null);
  return (
    <QueryClientProvider client={new QueryClient()}>
      <HelpPanel
        open
        onOpenChange={() => {}}
        entries={ENTRIES}
        routeId="/deals"
        articleId={articleId}
        onArticleChange={setArticleId}
        loadArticle={async (id) => ARTICLES[id] ?? { html: "" }}
        onNavigate={props.onNavigate ?? (() => {})}
        onStartTour={props.onStartTour}
        onNewsSeen={props.onNewsSeen}
      />
    </QueryClientProvider>
  );
}

describe("HelpPanel", () => {
  it("abre no que vale para a tela, segue os links e volta pelo caminho", async () => {
    const user = userEvent.setup();
    const navigate = vi.fn();
    render(<Harness onNavigate={navigate} />);

    expect(await screen.findByRole("button", { name: /Oportunidades/ })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /Mudar a etapa/ }));
    expect(await screen.findByRole("heading", { name: "Mudar a etapa" })).toBeInTheDocument();

    await user.click(await screen.findByRole("link", { name: "abra o funil" }));
    expect(navigate).toHaveBeenCalledWith("/deals");

    await user.click(screen.getByRole("link", { name: "etapa" }));
    expect(await screen.findByText("Cada coluna do funil.")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Voltar" }));
    expect(await screen.findByRole("heading", { name: "Mudar a etapa" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Voltar" }));
    expect(await screen.findByRole("tab", { name: "Nesta tela" })).toBeInTheDocument();
  });

  it("busca por palavra-chave e marca as novidades como vistas", async () => {
    const user = userEvent.setup();
    const seen = vi.fn();
    render(<Harness onNewsSeen={seen} />);

    await user.type(screen.getByRole("searchbox", { name: "Buscar na ajuda" }), "fase");
    expect(await screen.findByRole("button", { name: /Etapa/ })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Oportunidades/ })).not.toBeInTheDocument();

    await user.clear(screen.getByRole("searchbox", { name: "Buscar na ajuda" }));
    await user.click(screen.getByRole("tab", { name: /Novidades/ }));
    expect(seen).toHaveBeenCalledWith("2026-10-22");
  });

  it("o 'Mostrar como' entrega os passos", async () => {
    const user = userEvent.setup();
    const start = vi.fn();
    render(<Harness onStartTour={start} />);

    await user.click(await screen.findByRole("button", { name: /Mudar a etapa/ }));
    await user.click(await screen.findByRole("button", { name: "Mostrar como" }));
    expect(start).toHaveBeenCalledWith(ARTICLES["tasks/move-deal"]!.tour);
  });
});

describe("Tour", () => {
  it("sem nenhum passo na tela, acaba na hora", () => {
    const end = vi.fn();
    render(<Tour steps={[{ anchor: "nada", title: "x", body: "y" }]} onEnd={end} />);
    expect(end).toHaveBeenCalledWith(false);
  });
});
