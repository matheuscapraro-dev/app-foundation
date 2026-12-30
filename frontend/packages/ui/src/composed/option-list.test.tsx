import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { OptionList } from "./option-list";

const OPTIONS = [
  {
    value: "replace",
    label: "Versão nova de Planta baixa",
    description: "Vira a versão 2",
    badge: "Sugerido",
  },
  { value: "memorial", label: "Memorial", description: "Esperando na lista" },
  { value: "new", label: "Documento novo" },
] as const;

type Value = (typeof OPTIONS)[number]["value"];

function setup(initial: Value | null) {
  const onValueChange = vi.fn();

  function Harness() {
    const [value, setValue] = useState<Value | null>(initial);
    return (
      <OptionList
        label="O que o arquivo é"
        value={value}
        onValueChange={(next) => {
          onValueChange(next);
          setValue(next);
        }}
        options={OPTIONS}
      />
    );
  }

  render(<Harness />);
  const radio = (name: RegExp) => screen.getByRole("radio", { name });

  return { onValueChange, radio };
}

describe("OptionList", () => {
  it("é um grupo de rádio com nome; cada opção diz o que faz e só a escolhida fica marcada", () => {
    const { radio } = setup("memorial");

    expect(screen.getByRole("radiogroup", { name: "O que o arquivo é" })).toBeInTheDocument();
    expect(radio(/^Versão nova de Planta baixa Vira a versão 2 Sugerido$/)).toHaveAttribute(
      "aria-checked",
      "false",
    );
    expect(radio(/^Memorial/)).toHaveAttribute("aria-checked", "true");
    expect(radio(/^Memorial/)).toHaveAttribute("tabindex", "0");
    expect(radio(/^Documento novo/)).toHaveAttribute("tabindex", "-1");
  });

  it("sem nada escolhido, o Tab entra na primeira opção", () => {
    const { radio } = setup(null);

    expect(radio(/^Versão nova/)).toHaveAttribute("tabindex", "0");
    expect(screen.queryByRole("radio", { checked: true })).not.toBeInTheDocument();
  });

  it("um toque escolhe, e as setas trocam levando o foco, dando a volta nas pontas", () => {
    const { onValueChange, radio } = setup("replace");

    fireEvent.click(radio(/^Documento novo/));
    expect(onValueChange).toHaveBeenLastCalledWith("new");

    fireEvent.keyDown(radio(/^Documento novo/), { key: "ArrowDown" });
    expect(onValueChange).toHaveBeenLastCalledWith("replace");
    expect(radio(/^Versão nova/)).toHaveFocus();

    fireEvent.keyDown(radio(/^Versão nova/), { key: "ArrowUp" });
    expect(onValueChange).toHaveBeenLastCalledWith("new");
  });
});
