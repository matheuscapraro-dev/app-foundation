import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { ConfirmDialog } from "./confirm-dialog";

describe("ConfirmDialog", () => {
  it("diz o que vai acontecer e só age no botão da ação", () => {
    const onConfirm = vi.fn();
    const onOpenChange = vi.fn();
    render(
      <ConfirmDialog
        open
        onOpenChange={onOpenChange}
        title="Apagar Comercial?"
        description="O canal sai do Exemplo."
        confirmLabel="Apagar"
        onConfirm={onConfirm}
        destructive
      />,
    );

    expect(screen.getByRole("dialog", { name: "Apagar Comercial?" })).toBeInTheDocument();
    expect(screen.getByText("O canal sai do Exemplo.")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Apagar" }));
    expect(onConfirm).toHaveBeenCalledOnce();
  });

  it("em andamento, trava os dois botões", () => {
    render(
      <ConfirmDialog
        open
        onOpenChange={vi.fn()}
        title="Remover Bia?"
        description="Ela perde o acesso."
        confirmLabel="Remover"
        onConfirm={vi.fn()}
        pending
      />,
    );

    expect(screen.getByRole("button", { name: /Remover/ })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Cancelar" })).toBeDisabled();
  });
});
