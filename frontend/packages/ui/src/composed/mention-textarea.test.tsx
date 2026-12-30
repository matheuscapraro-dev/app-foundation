import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { MentionTextarea, type MentionPerson } from "./mention-textarea";

const PEOPLE: MentionPerson[] = [
  { id: "1", name: "Ana Souza" },
  { id: "2", name: "Bruno Sá" },
  { id: "3", name: "Bia Lima" },
];

function setup() {
  const onMention = vi.fn();
  const onKeyDown = vi.fn();

  function Harness() {
    const [value, setValue] = useState("");
    return (
      <MentionTextarea
        aria-label="Nota"
        value={value}
        onValueChange={setValue}
        people={PEOPLE}
        onMention={onMention}
        onKeyDown={onKeyDown}
      />
    );
  }

  render(<Harness />);
  const field = screen.getByRole("combobox", { name: "Nota" });
  // Digitar é trocar o valor com o cursor no fim, como o navegador faz.
  const type = (text: string) => fireEvent.change(field, { target: { value: text } });
  const press = (key: string, init: KeyboardEventInit = {}) => fireEvent.keyDown(field, { key, ...init });
  return { field, onMention, onKeyDown, type, press };
}

describe("MentionTextarea", () => {
  it("o @ sugere a equipe, filtra enquanto digita e o teclado escolhe", () => {
    const { field, onMention, type, press } = setup();

    type("Fala com @b");
    const list = screen.getByRole("listbox", { name: "Pessoas da equipe" });
    expect(field).toHaveAttribute("aria-expanded", "true");
    expect(screen.getAllByRole("option").map((option) => option.textContent)).toEqual([
      "BSBruno Sá",
      "BLBia Lima",
    ]);
    expect(field).toHaveAttribute("aria-activedescendant", screen.getAllByRole("option")[0]!.id);

    press("ArrowDown");
    press("Enter");

    expect(field).toHaveValue("Fala com @Bia Lima ");
    expect(onMention).toHaveBeenCalledWith(PEOPLE[2]);
    expect(list).not.toBeInTheDocument();
    expect(field).toHaveAttribute("aria-expanded", "false");
  });

  it("clicar numa pessoa escolhe sem tirar o foco do campo", () => {
    const { field, type } = setup();
    field.focus();

    type("@an");
    fireEvent.pointerDown(screen.getByRole("option", { name: /Ana Souza/ }));

    expect(field).toHaveValue("@Ana Souza ");
    expect(field).toHaveFocus();
  });

  it("Esc fecha só a lista, e as outras teclas seguem para quem usa", () => {
    const { field, onKeyDown, type, press } = setup();

    type("@zé");
    expect(screen.getByRole("listbox")).toHaveTextContent("Ninguém da equipe com “zé”");

    press("Escape");
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
    expect(field).toHaveValue("@zé");

    press("Enter", { ctrlKey: true });
    expect(onKeyDown).toHaveBeenLastCalledWith(expect.objectContaining({ key: "Enter", ctrlKey: true }));
  });

  it("um e-mail não abre a lista", () => {
    const { type } = setup();

    type("ana@empresa");

    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });

  it("a lista fecha quando quem usa limpa o texto (depois de salvar)", () => {
    function Cleared() {
      const [value, setValue] = useState("");
      return (
        <>
          <MentionTextarea aria-label="Nota" value={value} onValueChange={setValue} people={PEOPLE} />
          <button type="button" onClick={() => setValue("")}>
            Limpar
          </button>
        </>
      );
    }
    render(<Cleared />);
    fireEvent.change(screen.getByRole("combobox", { name: "Nota" }), { target: { value: "@b" } });
    expect(screen.getByRole("listbox")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Limpar" }));

    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });
});
