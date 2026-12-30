import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { SearchInput } from "./search-input";

const DEBOUNCE_MS = 300;

function setup(initialValue = "") {
  const onCommit = vi.fn();
  const view = render(<SearchInput value={initialValue} onCommit={onCommit} label="Buscar" />);
  const input = screen.getByRole<HTMLInputElement>("searchbox", { name: "Buscar" });
  const rerenderWith = (value: string) =>
    view.rerender(<SearchInput value={value} onCommit={onCommit} label="Buscar" />);
  const type = (text: string) => fireEvent.change(input, { target: { value: text } });
  const wait = (ms: number) => act(() => vi.advanceTimersByTime(ms));

  return { onCommit, input, rerenderWith, type, wait };
}

describe("SearchInput", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("só confirma a busca quando a pessoa para de digitar", () => {
    const { onCommit, input, type, wait } = setup();

    type("a");
    wait(DEBOUNCE_MS - 1);
    type("an");
    wait(DEBOUNCE_MS - 1);
    type(" ana ");

    expect(input.value).toBe(" ana ");
    expect(onCommit).not.toHaveBeenCalled();

    wait(DEBOUNCE_MS);

    expect(onCommit).toHaveBeenCalledExactlyOnceWith("ana");
  });

  it("não atropela a digitação quando a própria busca volta pela prop", () => {
    const { onCommit, input, rerenderWith, type, wait } = setup();

    type("an");
    wait(DEBOUNCE_MS);
    type("ana");
    wait(DEBOUNCE_MS);
    expect(onCommit.mock.calls).toEqual([["an"], ["ana"]]);

    // A URL costuma atualizar com atraso: "an" chega quando a pessoa já digitou mais.
    type("ana s");
    rerenderWith("an");
    expect(input.value).toBe("ana s");
    rerenderWith("ana");
    expect(input.value).toBe("ana s");
  });

  it("acompanha uma mudança vinda de fora", () => {
    const { input, rerenderWith } = setup("bruna");
    expect(input.value).toBe("bruna");

    rerenderWith("");

    expect(input.value).toBe("");
  });

  it("limpa na hora, sem esperar, e cancela a busca pendente", () => {
    const { onCommit, input, type, wait } = setup("bruna");

    type("bruna c");
    fireEvent.click(screen.getByRole("button", { name: "Limpar busca" }));

    expect(input.value).toBe("");
    expect(onCommit).toHaveBeenCalledExactlyOnceWith("");

    wait(DEBOUNCE_MS);
    expect(onCommit).toHaveBeenCalledTimes(1);
  });

  it("não confirma de novo um valor igual ao que já está em vigor", () => {
    const { onCommit, type, wait } = setup("ana");

    type("ana ");
    wait(DEBOUNCE_MS);

    expect(onCommit).not.toHaveBeenCalled();
  });
});
