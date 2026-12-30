import { act, fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { TooltipProvider } from "@foundation/ui/components/tooltip";
import { Hint } from "./hint";

describe("Hint", () => {
  it("mostra a dica ao focar o elemento, sem embrulhar o botão", async () => {
    render(
      <TooltipProvider delay={0}>
        <Hint label="Baixar o arquivo">
          <button type="button" aria-label="Baixar">
            ↓
          </button>
        </Hint>
      </TooltipProvider>,
    );

    const button = screen.getByRole("button", { name: "Baixar" });
    expect(button.parentElement).toBe(document.body.firstElementChild);
    await act(async () => {
      fireEvent.focus(button);
    });
    expect(await screen.findByText("Baixar o arquivo")).toBeInTheDocument();
  });

  it("sem texto, mostra só o elemento", () => {
    render(
      <Hint label={undefined}>
        <span>parada há 3 dias</span>
      </Hint>,
    );

    expect(screen.getByText("parada há 3 dias")).toBeInTheDocument();
    expect(screen.queryByRole("tooltip")).not.toBeInTheDocument();
  });
});
