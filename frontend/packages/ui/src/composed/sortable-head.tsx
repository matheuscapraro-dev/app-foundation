import { ArrowDownIcon, ArrowUpIcon } from "lucide-react";
import type { ReactNode } from "react";
import { TableHead } from "@foundation/ui/components/table";
import { nextSort, type SortDirection, type TableSort } from "@foundation/ui/lib/table-sort";
import { cn } from "@foundation/ui/lib/utils";

type SortableHeadProps<Column extends string> = {
  /** A coluna que este cabeçalho ordena. */
  column: Column;
  /** A ordem atual da lista; sem ordem, vale a padrão. */
  sort: TableSort<Column> | undefined;
  onSortChange: (sort: TableSort<Column> | undefined) => void;
  /** O sentido do primeiro clique. Padrão: crescente; data e valor costumam pedir `desc`. */
  first?: SortDirection;
  /** Coluna de número: o texto encosta à direita, como as células. */
  align?: "left" | "right";
  className?: string;
  children: ReactNode;
};

/**
 * Um cabeçalho de tabela que ordena: o primeiro clique ordena pela coluna, o segundo inverte e o
 * terceiro volta à ordem padrão da lista. Diz a ordem a leitores de tela (`aria-sort`) e mostra a seta
 * só na coluna ativa (ao passar o ponteiro nas outras, uma seta apagada avisa que dá para clicar).
 */
export function SortableHead<Column extends string>({
  column,
  sort,
  onSortChange,
  first = "asc",
  align = "left",
  className,
  children,
}: SortableHeadProps<Column>) {
  const direction = sort?.by === column ? sort.direction : undefined;
  const Arrow = (direction ?? first) === "asc" ? ArrowUpIcon : ArrowDownIcon;

  return (
    <TableHead
      className={cn(align === "right" && "text-right", className)}
      aria-sort={direction === "asc" ? "ascending" : direction === "desc" ? "descending" : "none"}
    >
      <button
        type="button"
        data-slot="sortable-head"
        onClick={() => onSortChange(nextSort(sort, column, first))}
        className={cn(
          "group/sort inline-flex items-center gap-1 rounded-sm outline-none hover:text-foreground focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:min-h-10",
          align === "right" && "flex-row-reverse",
          direction && "text-foreground",
        )}
      >
        {children}
        <Arrow
          aria-hidden="true"
          className={cn(
            "size-3.5 transition-opacity motion-reduce:transition-none",
            direction
              ? "opacity-100"
              : "opacity-0 group-hover/sort:opacity-40 group-focus-visible/sort:opacity-40",
          )}
        />
      </button>
    </TableHead>
  );
}
