import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { AnimatedNumber } from "./animated-number";

describe("AnimatedNumber", () => {
  it("mostra o número formatado em português, que é o que o leitor de tela e as provas leem", () => {
    render(<AnimatedNumber value={1234.5} format={{ style: "currency", currency: "BRL" }} />);

    expect(screen.getByText("R$ 1.234,50")).toBeInTheDocument();
  });

  it("sem formato, é um inteiro com separador de milhar", () => {
    render(<AnimatedNumber value={12000} />);

    expect(screen.getByText("12.000")).toBeInTheDocument();
  });
});
