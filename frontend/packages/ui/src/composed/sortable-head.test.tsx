import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@foundation/ui/components/table";
import { formatSort, nextSort, parseSort, sortRows, type TableSort } from "@foundation/ui/lib/table-sort";
import { SortableHead } from "./sortable-head";

type Bill = { name: string; due: string | null; amount: number };
type Column = "name" | "due" | "amount";

const bills: Bill[] = [
  { name: "Óleo", due: "2026-12-10", amount: 90 },
  { name: "aluguel", due: null, amount: 1200 },
  { name: "Luz 10", due: "2026-12-03", amount: 90 },
  { name: "Luz 2", due: "2026-12-20", amount: 310.5 },
];

const values: Record<Column, (bill: Bill) => string | number | null> = {
  name: (bill) => bill.name,
  due: (bill) => bill.due,
  amount: (bill) => bill.amount,
};

const names = (rows: readonly Bill[]) => rows.map((bill) => bill.name);

describe("a ordem de uma lista", () => {
  it("sem ordem escolhida, devolve a lista como veio", () => {
    expect(sortRows(bills, undefined, values)).toBe(bills);
  });

  it("texto em ordem alfabética sem ligar para acento e maiúscula, e número dentro do texto como número", () => {
    expect(names(sortRows(bills, { by: "name", direction: "asc" }, values))).toEqual([
      "aluguel",
      "Luz 2",
      "Luz 10",
      "Óleo",
    ]);
  });

  it("o vazio fica no fim nos dois sentidos, e o empate mantém a ordem padrão", () => {
    expect(names(sortRows(bills, { by: "due", direction: "asc" }, values))).toEqual([
      "Luz 10",
      "Óleo",
      "Luz 2",
      "aluguel",
    ]);
    expect(names(sortRows(bills, { by: "due", direction: "desc" }, values)).at(-1)).toBe("aluguel");
    expect(names(sortRows(bills, { by: "amount", direction: "asc" }, values)).slice(0, 2)).toEqual([
      "Óleo",
      "Luz 10",
    ]);
  });

  it("o clique ordena, inverte e volta à ordem padrão", () => {
    const first = nextSort<Column>(undefined, "amount", "desc");
    expect(first).toEqual({ by: "amount", direction: "desc" });
    const second = nextSort(first, "amount", "desc");
    expect(second).toEqual({ by: "amount", direction: "asc" });
    expect(nextSort(second, "amount", "desc")).toBeUndefined();
    expect(nextSort(second, "name")).toEqual({ by: "name", direction: "asc" });
  });

  it("vai para a URL como texto e volta; coluna desconhecida conta como sem ordem", () => {
    const columns = ["name", "due", "amount"] as const;
    expect(formatSort({ by: "due", direction: "desc" })).toBe("-due");
    expect(formatSort(undefined)).toBeUndefined();
    expect(parseSort("-due", columns)).toEqual({ by: "due", direction: "desc" });
    expect(parseSort("name", columns)).toEqual({ by: "name", direction: "asc" });
    expect(parseSort("-preco", columns)).toBeUndefined();
    expect(parseSort(undefined, columns)).toBeUndefined();
  });
});

function Bills() {
  const [sort, setSort] = useState<TableSort<Column>>();
  return (
    <Table>
      <TableHeader>
        <TableRow>
          <SortableHead column="name" sort={sort} onSortChange={setSort}>
            Descrição
          </SortableHead>
          <SortableHead column="amount" sort={sort} onSortChange={setSort} first="desc" align="right">
            Valor
          </SortableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {sortRows(bills, sort, values).map((bill) => (
          <TableRow key={bill.name}>
            <TableCell>{bill.name}</TableCell>
            <TableCell>{bill.amount}</TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  );
}

describe("SortableHead", () => {
  it("ordena as linhas pelo clique e diz a ordem a leitores de tela", () => {
    render(<Bills />);
    const amount = screen.getByRole("columnheader", { name: "Valor" });
    const firstRow = () => screen.getAllByRole("row")[1];

    expect(amount).toHaveAttribute("aria-sort", "none");
    expect(firstRow()).toHaveTextContent("Óleo");

    fireEvent.click(screen.getByRole("button", { name: "Valor" }));
    expect(amount).toHaveAttribute("aria-sort", "descending");
    expect(firstRow()).toHaveTextContent("aluguel");

    fireEvent.click(screen.getByRole("button", { name: "Valor" }));
    expect(amount).toHaveAttribute("aria-sort", "ascending");

    fireEvent.click(screen.getByRole("button", { name: "Descrição" }));
    expect(amount).toHaveAttribute("aria-sort", "none");
    expect(screen.getByRole("columnheader", { name: "Descrição" })).toHaveAttribute("aria-sort", "ascending");
    expect(firstRow()).toHaveTextContent("aluguel");
  });
});
