import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { StepList } from "./step-list";

describe("StepList", () => {
  it("diz o estado de cada etapa em texto, numa região que o leitor de tela acompanha", () => {
    render(
      <StepList
        label="Conferindo a caixa"
        steps={[
          { id: "a", label: "Encontrar o servidor", status: "done", detail: "Hostinger" },
          { id: "b", label: "Entrar na caixa", status: "error", detail: "Senha recusada." },
          { id: "c", label: "Conferir o envio", status: "pending" },
        ]}
      />,
    );

    const list = screen.getByRole("list", { name: "Conferindo a caixa" });
    expect(list).toHaveAttribute("aria-live", "polite");

    const [found, signIn, send] = within(list).getAllByRole("listitem");
    expect(found).toHaveTextContent("Encontrar o servidor: pronto");
    expect(found).toHaveTextContent("Hostinger");
    expect(signIn).toHaveTextContent("Entrar na caixa: com problema");
    expect(signIn).toHaveTextContent("Senha recusada.");
    expect(send).toHaveTextContent("Conferir o envio: a fazer");
  });
});
