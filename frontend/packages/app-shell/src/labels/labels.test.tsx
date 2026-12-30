import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { LabelSettingsScreen } from "./label-settings-screen";
import { LabelsEditor } from "./labels-editor";
import { labelsOf, sectionsFor, toggleLabel } from "./model";
import type { LabelCatalog } from "./types";

const catalog: LabelCatalog = {
  scopes: [
    { id: "task", name: "Tarefas" },
    { id: "project", name: "Projetos" },
  ],
  groups: [
    { id: "g-seg", name: "Segmento", selection: "One", scopes: ["task"], required: true },
    { id: "g-cat", name: "Categoria", selection: "Many", scopes: ["project"], required: false },
  ],
  labels: [
    { id: "l-varejo", name: "Varejo", color: "Green", groupId: "g-seg", usageCount: 2 },
    { id: "l-industria", name: "Indústria", color: "Blue", groupId: "g-seg", usageCount: 0 },
    { id: "l-obra", name: "Obra", color: "Amber", groupId: "g-cat", usageCount: 1 },
    { id: "l-urgente", name: "Urgente", color: "Red", groupId: null, usageCount: 1 },
  ],
  maxPerItem: 20,
};

describe("regras das etiquetas na tela", () => {
  it("mostra só os grupos do escopo, os de escolha única primeiro, e as soltas no fim", () => {
    expect(sectionsFor(catalog, "task").map((section) => section.group?.name ?? "soltas")).toEqual([
      "Segmento",
      "soltas",
    ]);
  });

  it("num grupo de escolha única, ligar uma desliga a outra", () => {
    const next = toggleLabel(["l-varejo", "l-urgente"], catalog.labels[1]!, catalog);
    expect(next).toEqual(["l-urgente", "l-industria"]);
  });

  it("ordena as do registro pelo tipo e some com as que saíram do catálogo", () => {
    expect(
      labelsOf(["l-urgente", "l-obra", "l-varejo", "sumiu"], catalog).map((label) => label.name),
    ).toEqual(["Varejo", "Obra", "Urgente"]);
  });
});

describe("escolher as etiquetas de um registro", () => {
  it("marca na hora e cria a solta que não existe", async () => {
    const calls = fakeApi({
      "GET /api/v1/labels": catalog,
      "POST /api/v1/labels": () => ({
        body: { id: "l-novo", name: "Cliente VIP", color: "Gray", groupId: null, usageCount: 0 },
      }),
    });
    const onChange = vi.fn();
    const user = userEvent.setup();
    renderScreen(
      <LabelsEditor selected={["l-varejo"]} scope="task" canCreate onChange={onChange} onClose={() => {}} />,
      { me: someone },
    );

    await user.click(await screen.findByRole("checkbox", { name: "Indústria" }));
    expect(onChange).toHaveBeenLastCalledWith(["l-industria"]);
    expect(screen.queryByText("Obra")).not.toBeInTheDocument();

    await user.type(screen.getByLabelText("Buscar etiqueta"), "Cliente VIP{Enter}");
    await waitFor(() => expect(onChange).toHaveBeenLastCalledWith(["l-varejo", "l-novo"]));
    expect(calls.find((call) => call.route === "POST /api/v1/labels")?.body).toEqual({
      name: "Cliente VIP",
      color: "Gray",
    });
  });
});

describe("tela de etiquetas", () => {
  it("lista os grupos com a regra e o uso com o nome do app", async () => {
    fakeApi({ "GET /api/v1/labels": catalog });
    renderScreen(<LabelSettingsScreen itemNames={["tarefa", "tarefas"]} />, { me: someone });

    expect(await screen.findByText("Uma por registro · Tarefas · obrigatória")).toBeInTheDocument();
    expect(screen.getByText("2 tarefas")).toBeInTheDocument();
    expect(screen.getAllByText("1 tarefa")).toHaveLength(2);
  });
});
