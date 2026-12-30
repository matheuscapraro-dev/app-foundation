import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { StageProgress } from "./stage-progress";

const STEPS = [
  { id: "new", label: "Novo" },
  { id: "review", label: "Em análise" },
  { id: "released", label: "Liberado para produção" },
];

describe("StageProgress", () => {
  it("marca a etapa atual e mostra o nome comprido inteiro, sem cortar com reticências", () => {
    render(<StageProgress label="Situação do pedido" steps={STEPS} currentId="review" />);

    const list = screen.getByRole("list", { name: "Situação do pedido" });
    expect(list.querySelector("[aria-current=step]")).toHaveTextContent("Em análise");

    const longName = screen.getByText("Liberado para produção");
    expect(longName).toHaveClass("line-clamp-2");
    expect(longName).not.toHaveClass("truncate");
    expect(longName).toHaveAttribute("title", "Liberado para produção");
  });

  it("leva para a etapa clicada quando dá para mudar", () => {
    const onSelect = vi.fn();
    render(
      <StageProgress
        label="Etapas"
        steps={STEPS}
        currentId="new"
        onSelect={onSelect}
        selectLabel={(name) => `Mover para ${name}`}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: "Mover para Liberado para produção" }));
    expect(onSelect).toHaveBeenCalledWith("released");
    expect(screen.queryByRole("button", { name: "Mover para Novo" })).toBeNull();
  });
});
