import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { SegmentedControl } from "./segmented-control";

const OPTIONS = [
  { value: "open", label: "Abertos" },
  { value: "won", label: "Ganhos" },
  { value: "lost", label: "Perdidos" },
] as const;

type Value = (typeof OPTIONS)[number]["value"];

function setup(initial: Value = "open") {
  const onValueChange = vi.fn();

  function Harness() {
    const [value, setValue] = useState<Value>(initial);
    return (
      <SegmentedControl
        label="Situação"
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
  const radio = (name: string) => screen.getByRole("radio", { name });

  return { onValueChange, radio };
}

describe("SegmentedControl", () => {
  it("é um grupo de rádio com nome, e só a opção escolhida fica marcada", () => {
    const { radio } = setup("won");

    expect(screen.getByRole("radiogroup", { name: "Situação" })).toBeInTheDocument();
    expect(radio("Ganhos")).toBeChecked();
    expect(radio("Abertos")).not.toBeChecked();
    expect(radio("Perdidos")).not.toBeChecked();
  });

  it("troca a opção com um clique", () => {
    const { onValueChange, radio } = setup();

    fireEvent.click(radio("Perdidos"));

    expect(onValueChange).toHaveBeenCalledWith("lost");
    expect(radio("Perdidos")).toBeChecked();
  });

  it("Tab entra só na opção marcada", () => {
    const { radio } = setup("won");

    expect(radio("Ganhos")).toHaveAttribute("tabindex", "0");
    expect(radio("Abertos")).toHaveAttribute("tabindex", "-1");
    expect(radio("Perdidos")).toHaveAttribute("tabindex", "-1");
  });

  it("as setas trocam a opção, levam o foco junto e dão a volta nas pontas", () => {
    const { onValueChange, radio } = setup();

    fireEvent.keyDown(radio("Abertos"), { key: "ArrowRight" });
    expect(radio("Ganhos")).toBeChecked();
    expect(radio("Ganhos")).toHaveFocus();

    fireEvent.keyDown(radio("Ganhos"), { key: "ArrowLeft" });
    fireEvent.keyDown(radio("Abertos"), { key: "ArrowLeft" });
    expect(radio("Perdidos")).toBeChecked();
    expect(radio("Perdidos")).toHaveFocus();

    fireEvent.keyDown(radio("Perdidos"), { key: "ArrowDown" });
    expect(radio("Abertos")).toBeChecked();
    expect(onValueChange.mock.calls.map(([value]) => value)).toEqual(["won", "open", "lost", "open"]);
  });

  it("outras teclas não mudam nada", () => {
    const { onValueChange, radio } = setup();

    fireEvent.keyDown(radio("Abertos"), { key: "a" });

    expect(onValueChange).not.toHaveBeenCalled();
  });

  it("sem esticar, as opções não encolhem (a fileira rola); esticada, dividem a largura", () => {
    const { radio } = setup();
    expect(radio("Abertos")).toHaveClass("shrink-0");

    render(
      <SegmentedControl
        label="Período"
        value="a"
        onValueChange={() => {}}
        options={[{ value: "a", label: "Semana" }]}
        stretch
      />,
    );
    const stretched = screen.getByRole("radio", { name: "Semana" });
    expect(stretched).toHaveClass("flex-1", "min-w-0");
    expect(stretched).not.toHaveClass("shrink-0");
  });
});
