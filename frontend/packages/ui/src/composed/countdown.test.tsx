import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { Countdown } from "./countdown";
import { SummaryCard } from "./summary-card";

const now = new Date(2026, 10, 27, 10, 0, 0);

describe("Countdown", () => {
  it("diz quanto falta, com o prazo exato e a urgência", () => {
    render(<Countdown to="2026-11-29" label="Validade" now={now} />);

    const time = screen.getByText(/faltam 2 dias/).closest("time")!;
    expect(time).toHaveAttribute("data-urgency", "soon");
    expect(time.getAttribute("title")).toMatch(/^Validade: /);
    expect(screen.getByText("Validade:", { exact: false })).toHaveClass("sr-only");
  });

  it("prazo passado aparece como atrasado", () => {
    render(<Countdown to="2026-11-25" now={now} />);

    expect(screen.getByText(/atrasado há/).closest("time")).toHaveAttribute("data-urgency", "overdue");
  });

  it("não mostra nada sem uma data", () => {
    const { container } = render(<Countdown to="sem data" now={now} />);
    expect(container).toBeEmptyDOMElement();
  });
});

describe("SummaryCard com a conta explicada", () => {
  it("abre a fórmula com os números de agora", async () => {
    render(
      <SummaryCard
        icon={<svg aria-hidden="true" />}
        label="Conversão"
        value="40%"
        explain={{
          meaning: "Das propostas com resposta, quantas viraram pedido.",
          formula: "Aceitas ÷ (aceitas + perdidas)",
          terms: [
            { label: "Aceitas", value: "12" },
            { label: "Perdidas", value: "18" },
          ],
          result: "12 ÷ 30 = 40%",
          note: "Últimos 30 dias.",
        }}
      />,
    );

    await userEvent.click(screen.getByRole("button", { name: "Como calculamos Conversão" }));

    expect(await screen.findByText("Aceitas ÷ (aceitas + perdidas)")).toBeInTheDocument();
    expect(screen.getByText("18")).toBeInTheDocument();
    expect(screen.getByText("= 12 ÷ 30 = 40%")).toBeInTheDocument();
  });
});
