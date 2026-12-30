import { fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { Gantt } from "@foundation/ui/composed/gantt";
import { GanttList } from "@foundation/ui/composed/gantt-list";
import type { GanttEditRequest, GanttRow } from "@foundation/ui/lib/gantt-types";

// O happy-dom não calcula layout: sem tamanho, a lista virtual não desenha nenhuma linha.
beforeEach(() => {
  vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockReturnValue({
    x: 0,
    y: 0,
    top: 0,
    left: 0,
    bottom: 600,
    right: 1000,
    width: 1000,
    height: 600,
    toJSON: () => ({}),
  } as DOMRect);
  vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(600);
  vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(1000);
  vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(1000);
  vi.spyOn(HTMLElement.prototype, "clientHeight", "get").mockReturnValue(600);
});

const rows: GanttRow[] = [
  {
    id: "p1",
    label: "PED-0045",
    textLabel: "PED-0045",
    hasChildren: true,
    expanded: true,
    deadline: "2026-12-03",
  },
  {
    id: "op1",
    label: "Eixo R04",
    textLabel: "Eixo R04",
    depth: 1,
    bars: [
      {
        id: "u",
        start: "2026-11-18",
        end: "2026-11-25",
        label: "Usinagem",
        description: "Usinagem, Tornopar",
        color: "Blue",
      },
      {
        id: "a",
        start: "2026-11-26",
        end: "2026-12-01",
        label: "Anodização",
        description: "Anodização, Lukol",
        color: "Orange",
        state: "late",
      },
    ],
    milestones: [{ id: "m1", date: "2026-11-25", label: "Coletar", state: "done" }],
  },
  {
    id: "op2",
    label: "Flange",
    textLabel: "Flange",
    depth: 1,
    bars: [
      {
        id: "f",
        start: "2026-11-19",
        end: "2026-11-24",
        description: "Corte, sem fornecedor",
        color: "Teal",
        locked: "all",
      },
    ],
  },
];

const base = {
  rows,
  from: "2026-11-01",
  to: "2026-12-31",
  today: "2026-11-18",
  zoom: "week" as const,
  label: "Plano do pedido",
};

describe("Gantt", () => {
  it("mostra as linhas, as barras pelo nome completo e os marcos", () => {
    render(<Gantt {...base} />);
    const grid = screen.getByRole("treegrid", { name: "Plano do pedido" });
    expect(within(grid).getByRole("button", { name: "Usinagem, Tornopar" })).toBeInTheDocument();
    expect(within(grid).getByRole("button", { name: "Anodização, Lukol" })).toHaveAttribute(
      "data-state",
      "late",
    );
    expect(within(grid).getByRole("img", { name: "Coletar" })).toHaveAttribute("data-state", "done");
    expect(within(grid).getByRole("button", { name: "Recolher PED-0045" })).toBeInTheDocument();
  });

  it("deixa só uma barra no Tab e começa pela primeira", () => {
    render(<Gantt {...base} />);
    expect(screen.getByRole("button", { name: "Usinagem, Tornopar" })).toHaveAttribute("tabindex", "0");
    expect(screen.getByRole("button", { name: "Anodização, Lukol" })).toHaveAttribute("tabindex", "-1");
  });

  it("recolhe a linha pelo botão", async () => {
    const onToggleRow = vi.fn();
    render(<Gantt {...base} onToggleRow={onToggleRow} />);
    await userEvent.click(screen.getByRole("button", { name: "Recolher PED-0045" }));
    expect(onToggleRow).toHaveBeenCalledWith("p1");
  });

  it("move um dia útil com Alt+→, pede a prévia, anuncia e grava com Enter", () => {
    const onPreview = vi.fn((request: GanttEditRequest) => ({
      bars: { [request.barId]: { start: request.start, end: request.end } },
      message: "Entrega 01/12 → 02/12",
      tone: "warning" as const,
    }));
    const onCommit = vi.fn();
    render(<Gantt {...base} onPreview={onPreview} onCommit={onCommit} />);
    const bar = screen.getByRole("button", { name: "Usinagem, Tornopar" });
    bar.focus();
    fireEvent.keyDown(bar, { key: "ArrowRight", altKey: true });
    expect(onPreview).toHaveBeenLastCalledWith({
      kind: "move",
      barId: "u",
      barIds: ["u"],
      start: "2026-11-19",
      end: "2026-11-26",
    });
    expect(screen.getAllByText("Entrega 01/12 → 02/12").length).toBeGreaterThan(0);
    fireEvent.keyDown(bar, { key: "Enter" });
    expect(onCommit).toHaveBeenCalledTimes(1);
    expect(onCommit.mock.calls[0]![0]).toMatchObject({ start: "2026-11-19", end: "2026-11-26" });
  });

  it("pula o fim de semana e estica o fim com Shift+Alt", () => {
    const onPreview = vi.fn(() => null);
    render(<Gantt {...base} onPreview={onPreview} />);
    const bar = screen.getByRole("button", { name: "Anodização, Lukol" });
    bar.focus();
    fireEvent.keyDown(bar, { key: "ArrowRight", altKey: true, shiftKey: true });
    expect(onPreview).toHaveBeenLastCalledWith(
      expect.objectContaining({ kind: "resize-end", start: "2026-11-26", end: "2026-12-02" }),
    );
  });

  it("cancela com Esc e não grava", () => {
    const onCommit = vi.fn();
    render(<Gantt {...base} onCommit={onCommit} />);
    const bar = screen.getByRole("button", { name: "Usinagem, Tornopar" });
    bar.focus();
    fireEvent.keyDown(bar, { key: "ArrowRight", altKey: true });
    fireEvent.keyDown(bar, { key: "Escape" });
    fireEvent.keyDown(bar, { key: "Enter" });
    expect(onCommit).not.toHaveBeenCalled();
  });

  it("com confirmação, Enter abre o cartão do app em vez de gravar", async () => {
    const onCommit = vi.fn();
    render(
      <Gantt
        {...base}
        onCommit={onCommit}
        renderConfirm={({ confirm }) => (
          <button type="button" onClick={confirm}>
            Confirmar
          </button>
        )}
      />,
    );
    const bar = screen.getByRole("button", { name: "Usinagem, Tornopar" });
    bar.focus();
    fireEvent.keyDown(bar, { key: "ArrowRight", altKey: true });
    fireEvent.keyDown(bar, { key: "Enter" });
    expect(onCommit).not.toHaveBeenCalled();
    await userEvent.click(
      within(screen.getByRole("dialog", { name: "Confirmar a mudança" })).getByRole("button", {
        name: "Confirmar",
      }),
    );
    expect(onCommit).toHaveBeenCalledTimes(1);
  });

  it("não mexe em barra travada", () => {
    const onPreview = vi.fn(() => null);
    render(<Gantt {...base} onPreview={onPreview} />);
    const bar = screen.getByRole("button", { name: "Corte, sem fornecedor" });
    bar.focus();
    fireEvent.keyDown(bar, { key: "ArrowRight", altKey: true });
    expect(onPreview).not.toHaveBeenCalled();
  });

  it("anda pelas barras com as setas e abre com Enter", () => {
    const onBarActivate = vi.fn();
    render(<Gantt {...base} onBarActivate={onBarActivate} />);
    const bar = screen.getByRole("button", { name: "Usinagem, Tornopar" });
    bar.focus();
    fireEvent.keyDown(bar, { key: "ArrowDown" });
    const below = screen.getByRole("button", { name: "Corte, sem fornecedor" });
    expect(below).toHaveAttribute("tabindex", "0");
    fireEvent.keyDown(below, { key: "Enter" });
    expect(onBarActivate).toHaveBeenCalledWith("f");
  });

  it("sem prévia nem gravação ninguém edita: Alt+→ não propõe nada", () => {
    render(<Gantt {...base} />);
    const bar = screen.getByRole("button", { name: "Usinagem, Tornopar" });
    bar.focus();
    fireEvent.keyDown(bar, { key: "ArrowRight", altKey: true });
    expect(document.querySelector("[data-slot='gantt-preview-chip']")).toBeNull();
    expect(document.querySelector("[data-slot='gantt-grip']")).toBeNull();
  });

  it("quem edita vê as alças de esticar, e o botão Hoje está sempre no canto", () => {
    render(<Gantt {...base} onCommit={vi.fn()} />);
    expect(document.querySelectorAll("[data-slot='gantt-grip']").length).toBeGreaterThan(0);
    expect(screen.getByRole("button", { name: "Hoje" })).toBeInTheDocument();
  });

  it("mostra o vazio quando não há linhas", () => {
    render(<Gantt {...base} rows={[]} empty="Nenhum pedido com plano" />);
    expect(screen.getByText("Nenhum pedido com plano")).toBeInTheDocument();
  });
});

describe("GanttList", () => {
  it("lista as barras com estado e datas por extenso", async () => {
    const onBarActivate = vi.fn();
    render(
      <GanttList
        rows={rows}
        label="Plano em lista"
        onBarActivate={onBarActivate}
        stateText={{ late: "Atrasada" }}
      />,
    );
    expect(screen.getByText(/Atrasada · 26\/11 a 01\/12/)).toBeInTheDocument();
    expect(screen.getByText(/Coletar 25\/11 \(feito\)/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Usinagem, Tornopar" }));
    expect(onBarActivate).toHaveBeenCalledWith("u");
  });
});
