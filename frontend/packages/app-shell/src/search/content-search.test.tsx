import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { CommandPalette } from "@foundation/app-shell/palette/command-palette";
import { contentSearchSection } from "@foundation/app-shell/palette/sections";
import type { SearchHit } from "./api";

const hit: SearchHit = {
  kind: "note",
  sourceId: "n1",
  title: "Nota da tarefa Trocar o piso",
  snippet: "O cliente reclamou do prazo de entrega.",
  occurredAt: "2026-10-26T10:00:00Z",
  path: "/tasks/1?note=n1",
  links: ["tasks/task/1"],
  score: 0.03,
};

describe("busca no conteúdo pela paleta", () => {
  it("busca a partir de três letras, mostra o trecho mesmo sem a palavra e abre o registro", async () => {
    const calls = fakeApi({ "GET /api/v1/search": { items: [hit, { ...hit, sourceId: "n2", path: null }] } });
    const user = userEvent.setup();
    renderScreen(
      <CommandPalette sections={[contentSearchSection({ kinds: { note: { label: "Nota" } } })]} />,
      { me: someone },
    );

    await user.keyboard("{Control>}k{/Control}");
    await user.type(await screen.findByRole("combobox"), "at");
    expect(calls).toHaveLength(0);

    await user.type(screen.getByRole("combobox"), "raso");
    const option = await screen.findByRole("option", { name: /Trocar o piso/ });
    expect(option).toHaveTextContent("Nota");
    // O trecho achado pelo sentido não tem a palavra digitada, e mesmo assim não há "Nada encontrado".
    await waitFor(() => expect(screen.queryByText("Nada encontrado.")).not.toBeInTheDocument());
    // O trecho sem caminho não abre em lugar nenhum: fica de fora.
    expect(screen.getAllByRole("option")).toHaveLength(1);
    expect(calls.filter((call) => call.route === "GET /api/v1/search")).toHaveLength(1);

    await user.click(option);
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });

  it("some quando quem está logado não pode buscar em nada", async () => {
    fakeApi({ "GET /api/v1/search": () => ({ status: 403, body: { code: "search.forbidden" } }) });
    const user = userEvent.setup();
    renderScreen(<CommandPalette sections={[contentSearchSection()]} />, { me: someone });

    await user.keyboard("{Control>}k{/Control}");
    await user.type(await screen.findByRole("combobox"), "atraso");

    expect(await screen.findByText("Buscando…")).toBeInTheDocument();
    expect(screen.queryByText("Nada encontrado.")).not.toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText("No conteúdo")).not.toBeInTheDocument());
    expect(screen.getByText("Nada encontrado.")).toBeInTheDocument();
  });
});
