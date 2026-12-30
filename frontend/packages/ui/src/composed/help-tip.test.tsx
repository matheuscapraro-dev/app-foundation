import { act, fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Coachmark } from "./coachmark";
import { HelpTip } from "./help-tip";

describe("HelpTip", () => {
  it("explica ao tocar e leva ao 'Saiba mais'", async () => {
    const more = vi.fn();
    render(
      <HelpTip label="O que é Etapa?" title="Etapa" more={{ label: "Saiba mais", onSelect: more }}>
        Em que ponto a oportunidade está no funil.
      </HelpTip>,
    );

    expect(screen.queryByText("Em que ponto a oportunidade está no funil.")).not.toBeInTheDocument();
    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "O que é Etapa?" }));
    });
    expect(await screen.findByText("Em que ponto a oportunidade está no funil.")).toBeInTheDocument();
    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "Saiba mais" }));
    });
    expect(more).toHaveBeenCalledOnce();
  });
});

describe("Coachmark", () => {
  it("diz o passo, avança e sai pelo Esc", async () => {
    const next = vi.fn();
    const close = vi.fn();
    const { rerender } = render(<button type="button">Filtros</button>);
    const anchor = screen.getByRole("button", { name: "Filtros" });

    rerender(
      <>
        <button type="button">Filtros</button>
        <Coachmark anchor={anchor} title="Filtrar o quadro" step={1} total={2} onNext={next} onClose={close}>
          Escolha o que aparece.
        </Coachmark>
      </>,
    );

    expect(await screen.findByText("Passo 1 de 2")).toBeInTheDocument();
    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "Próximo" }));
    });
    expect(next).toHaveBeenCalledOnce();
    await act(async () => {
      fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });
    });
    expect(close).toHaveBeenCalled();
  });

  it("no último passo, o botão conclui", async () => {
    render(<span>alvo</span>);
    const anchor = screen.getByText("alvo");
    render(
      <Coachmark
        anchor={anchor}
        title="Pronto"
        step={2}
        total={2}
        onNext={() => {}}
        onBack={() => {}}
        onClose={() => {}}
      >
        Fim.
      </Coachmark>,
    );

    expect(await screen.findByRole("button", { name: "Concluir" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Voltar" })).toBeInTheDocument();
  });
});
