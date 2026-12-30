import type { ReactNode } from "react";
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableFooter,
  TableHead,
  TableHeader,
  TableRow,
} from "@foundation/ui/components/table";
import { SortableHead } from "@foundation/ui/composed/sortable-head";
import { pinnedName } from "@foundation/ui/lib/table-pin";
import type { TableSort } from "@foundation/ui/lib/table-sort";
import { cn } from "@foundation/ui/lib/utils";

/** A ordem de uma tabela que ordena: a coluna de cada título (na ordem de `columns`) e a ordem atual. */
export type ReportTableSorting<Column extends string> = {
  keys: readonly Column[];
  sort: TableSort<Column> | undefined;
  onSortChange: (sort: TableSort<Column> | undefined) => void;
};

type ReportTableProps<Column extends string> = {
  /** O que a tabela mostra, para leitores de tela. */
  caption: string;
  columns: readonly string[];
  rows: readonly { key: string; cells: readonly ReactNode[] }[];
  /** Com ela, os títulos ordenam (as linhas já chegam na ordem pedida). Série no tempo e etapas não ordenam. */
  sorting?: ReportTableSorting<Column>;
  /** A linha do total, destacada no pé da tabela. */
  footer?: readonly ReactNode[];
};

// Em tela estreita o nome fica preso à esquerda enquanto os números passam por baixo: quem rola
// até a última coluna continua sabendo de quem é cada número.
const name = pinnedName(false);

/** Os números de um relatório em tabela: a primeira coluna é o nome, as outras são números alinhados à direita. */
export function ReportTable<Column extends string = never>({
  caption,
  columns,
  rows,
  sorting,
  footer,
}: ReportTableProps<Column>) {
  return (
    <Table>
      <TableCaption className="sr-only">{caption}</TableCaption>
      <TableHeader>
        <TableRow>
          {columns.map((column, index) =>
            sorting ? (
              // O nome começa de A a Z; os números, do maior, que é o que se procura num relatório.
              <SortableHead
                key={column}
                column={sorting.keys[index]!}
                sort={sorting.sort}
                onSortChange={sorting.onSortChange}
                first={index > 0 ? "desc" : "asc"}
                align={index > 0 ? "right" : "left"}
                className={index > 0 ? undefined : name.head}
              >
                {column}
              </SortableHead>
            ) : (
              <TableHead key={column} className={cn(index > 0 ? "text-right" : name.head)}>
                {column}
              </TableHead>
            ),
          )}
        </TableRow>
      </TableHeader>
      <TableBody>
        {rows.map((row) => (
          <TableRow key={row.key}>
            {row.cells.map((cell, index) => (
              <TableCell
                key={index}
                className={cn(index > 0 ? "text-right tabular-nums" : cn("max-w-44 truncate", name.cell))}
              >
                {cell}
              </TableCell>
            ))}
          </TableRow>
        ))}
      </TableBody>
      {footer ? (
        <TableFooter>
          <TableRow>
            {footer.map((cell, index) => (
              <TableCell
                key={index}
                className={cn("font-medium", index > 0 ? "text-right tabular-nums" : name.cell)}
              >
                {cell}
              </TableCell>
            ))}
          </TableRow>
        </TableFooter>
      ) : null}
    </Table>
  );
}
