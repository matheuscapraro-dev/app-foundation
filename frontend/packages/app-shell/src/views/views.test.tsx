import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import type { SavedView } from "./api";
import { SavedViewsMenu } from "./saved-views-menu";

const team: SavedView = {
  id: "v1",
  board: "tasks",
  name: "Atrasadas",
  query: "late=true",
  shared: true,
  mine: false,
};
const mine: SavedView = {
  id: "v2",
  board: "tasks",
  name: "Minhas",
  query: "owner=me",
  shared: false,
  mine: true,
};

describe("visões salvas", () => {
  it("aplica uma visão e atualiza a aplicada com os filtros de agora", async () => {
    const calls = fakeApi({
      "GET /api/v1/saved-views": [team, mine],
      "PUT /api/v1/saved-views/v2": () => ({ body: { ...mine, query: "owner=me&late=true" } }),
    });
    const onApply = vi.fn();
    const user = userEvent.setup();
    renderScreen(
      <SavedViewsMenu
        board="tasks"
        activeId="v2"
        currentQuery="owner=me&late=true"
        canShare={false}
        onApply={onApply}
        suggestions={[{ key: "hoje", name: "Para hoje", query: "due=today" }]}
      />,
      { me: someone },
    );

    await user.click(await screen.findByRole("button", { name: /Minhas/ }));
    await user.click(await screen.findByRole("menuitem", { name: "Atrasadas" }));
    expect(onApply).toHaveBeenCalledWith(team);

    await user.click(screen.getByRole("button", { name: /Minhas/ }));
    await user.click(await screen.findByRole("menuitem", { name: /Atualizar “Minhas”/ }));
    await waitFor(() =>
      expect(calls.find((call) => call.route === "PUT /api/v1/saved-views/v2")?.body).toEqual({
        name: "Minhas",
        query: "owner=me&late=true",
      }),
    );
  });

  it("avisa quando os filtros mudaram depois de aplicar e volta à visão salva", async () => {
    fakeApi({ "GET /api/v1/saved-views": [team, mine] });
    const onApply = vi.fn();
    const user = userEvent.setup();
    renderScreen(
      <SavedViewsMenu
        board="tasks"
        activeId="v2"
        currentQuery="owner=me&late=true"
        normalize={(view) => view.query}
        canShare={false}
        onApply={onApply}
      />,
      { me: someone },
    );

    await user.click(await screen.findByRole("button", { name: /Minhas\s*alterada/ }));
    await user.click(await screen.findByRole("menuitem", { name: "Voltar a “Minhas” como foi salva" }));
    expect(onApply).toHaveBeenCalledWith(mine);
  });
});
