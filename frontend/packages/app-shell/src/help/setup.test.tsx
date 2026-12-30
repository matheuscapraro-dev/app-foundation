import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { HelpContentContext } from "@foundation/app-shell/help/content";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import type { SetupProgress } from "./api";
import { SetupCard } from "./setup-card";

const progress: SetupProgress = {
  steps: [
    {
      id: "labels",
      scope: "Company",
      title: "Criar as etiquetas",
      description: "Organizam as tarefas.",
      href: "/settings/labels",
      done: false,
      canDo: false,
    },
    {
      id: "first-task",
      scope: "Personal",
      title: "Criar a primeira tarefa",
      description: "Cada trabalho é uma tarefa.",
      href: "/tasks?new=true",
      done: false,
      canDo: true,
    },
    {
      id: "team",
      scope: "Company",
      title: "Convidar a equipe",
      description: "",
      href: "/team",
      done: true,
      canDo: true,
    },
  ],
  done: 1,
  total: 3,
};

const content = {
  loadIndex: () => Promise.resolve({ entries: [], articles: {} }),
  latestNews: null,
  setupPath: "/settings/setup",
};

describe("cartão de primeiros passos", () => {
  it("mostra o que falta, o que a pessoa pode fazer primeiro, e fechado não volta", async () => {
    const calls = fakeApi({
      "GET /api/v1/help/state": { setupCardDismissed: false, lastSeenNews: null },
      "GET /api/v1/help/setup": progress,
      "PUT /api/v1/help/state": () => ({ body: { setupCardDismissed: true, lastSeenNews: null } }),
    });
    const user = userEvent.setup();
    renderScreen(
      <HelpContentContext value={content}>
        <SetupCard />
      </HelpContentContext>,
      { me: someone },
    );

    const items = await screen.findAllByRole("listitem");
    expect(items.map((item) => item.textContent)).toEqual([
      expect.stringContaining("Criar a primeira tarefa"),
      expect.stringContaining("Quem administra a empresa faz este passo."),
    ]);
    expect(screen.getByRole("link", { name: "Ver todos os passos" })).toHaveAttribute(
      "href",
      "/settings/setup",
    );

    await user.click(screen.getByRole("button", { name: "Fechar os primeiros passos" }));
    await waitFor(() =>
      expect(screen.queryByRole("region", { name: "Primeiros passos" })).not.toBeInTheDocument(),
    );
    expect(calls.find((call) => call.route === "PUT /api/v1/help/state")?.body).toEqual({
      dismissSetupCard: true,
    });
  });
});
