import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@foundation/ui/components/table";
import { useRowSelection } from "@foundation/ui/hooks/use-row-selection";
import { SelectionBar, SelectionCell, SelectionHead } from "./row-selection";

function List({
  ids,
  onAct = () => {},
  onOpen = () => {},
}: {
  ids: string[];
  onAct?: (selected: string[]) => void;
  onOpen?: () => void;
}) {
  const selection = useRowSelection(ids);
  return (
    <>
      <SelectionBar selection={selection} noun={{ one: "cotação", many: "cotações" }}>
        <button type="button" onClick={() => onAct(selection.selected)}>
          Agir
        </button>
      </SelectionBar>
      <Table>
        <TableHeader>
          <TableRow>
            <SelectionHead selection={selection} />
          </TableRow>
        </TableHeader>
        <TableBody>
          {ids.map((id) => (
            <TableRow key={id} onClick={onOpen}>
              <SelectionCell selection={selection} id={id} label={`Marcar ${id}`} />
              <TableCell>{id}</TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </>
  );
}

const box = (name: string) => screen.getByRole("checkbox", { name });

describe("marcar linhas de uma lista", () => {
  it("a barra só aparece com algo marcado, conta e age no que está marcado, na ordem da lista", async () => {
    const act = vi.fn();
    const open = vi.fn();
    const user = userEvent.setup();
    render(<List ids={["a", "b", "c"]} onAct={act} onOpen={open} />);
    expect(screen.queryByRole("toolbar")).not.toBeInTheDocument();

    await user.click(box("Marcar c"));
    expect(screen.getByRole("toolbar")).toHaveTextContent("1 cotação");
    await user.click(box("Marcar a"));
    expect(screen.getByRole("toolbar")).toHaveTextContent("2 cotações");
    await user.click(screen.getByRole("button", { name: "Agir" }));

    expect(act).toHaveBeenCalledExactlyOnceWith(["a", "c"]);
    // Marcar não abre o registro da linha.
    expect(open).not.toHaveBeenCalled();
  });

  it("a barra fica fora da lista: aparecer não empurra as linhas debaixo do cursor", async () => {
    const user = userEvent.setup();
    const { container } = render(<List ids={["a", "b"]} />);

    await user.click(box("Marcar a"));
    expect(container).not.toContainElement(screen.getByRole("toolbar"));
  });

  it("o cabeçalho marca todas, mostra o meio-termo e desmarca", async () => {
    const user = userEvent.setup();
    render(<List ids={["a", "b"]} />);

    await user.click(box("Marcar a"));
    expect(box("Marcar todas as linhas")).toHaveAttribute("aria-checked", "mixed");
    await user.click(box("Marcar todas as linhas"));
    expect(screen.getByRole("toolbar")).toHaveTextContent("2 cotações");
    await user.click(box("Marcar todas as linhas"));
    expect(screen.queryByRole("toolbar")).not.toBeInTheDocument();
  });

  it("a linha que saiu da tela não entra na ação, nem volta marcada depois de outra escolha", async () => {
    const act = vi.fn();
    const user = userEvent.setup();
    const view = render(<List ids={["a", "b"]} onAct={act} />);
    await user.click(box("Marcar a"));

    view.rerender(<List ids={["b", "c"]} onAct={act} />);
    expect(screen.queryByRole("toolbar")).not.toBeInTheDocument();
    await user.click(box("Marcar b"));
    await user.click(screen.getByRole("button", { name: "Agir" }));
    expect(act).toHaveBeenCalledExactlyOnceWith(["b"]);

    view.rerender(<List ids={["a", "b"]} onAct={act} />);
    expect(box("Marcar a")).not.toBeChecked();
  });
});
