import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { SummaryCard } from "./summary-card";

const icon = <svg aria-hidden="true" />;

describe("SummaryCard", () => {
  it("mostra o rótulo, o número, o atalho e o rodapé", () => {
    render(
      <SummaryCard icon={icon} label="Contatos" value="1.280" action={<a href="/contacts">Ver todos</a>}>
        <p>12 novos esta semana</p>
      </SummaryCard>,
    );

    expect(screen.getByText("Contatos")).toBeInTheDocument();
    expect(screen.getByText("1.280")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver todos" })).toBeInTheDocument();
    expect(screen.getByText("12 novos esta semana")).toBeInTheDocument();
  });

  it("carregando, avisa que está ocupado e não mostra número", () => {
    const { container } = render(<SummaryCard icon={icon} label="Contatos" value="1.280" state="pending" />);

    expect(container.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(screen.queryByText("1.280")).not.toBeInTheDocument();
  });

  it("com erro, põe um traço no lugar do número e diz o porquê", () => {
    render(<SummaryCard icon={icon} label="Contatos" value="1.280" state="error" />);

    expect(screen.getByRole("img", { name: "Não foi possível carregar" })).toHaveTextContent("—");
    expect(screen.queryByText("1.280")).not.toBeInTheDocument();
  });
});
