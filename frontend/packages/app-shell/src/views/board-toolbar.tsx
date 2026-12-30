import { KanbanIcon, ListFilterIcon, TableIcon } from "lucide-react";
import { Suspense, type ComponentProps, type ReactNode } from "react";
import { Badge } from "@foundation/ui/components/badge";
import { Button } from "@foundation/ui/components/button";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { ResponsivePopover } from "@foundation/ui/composed/responsive-popover";
import { SearchInput } from "@foundation/ui/composed/search-input";
import { SegmentedControl } from "@foundation/ui/composed/segmented-control";

// As peças comuns às barras das listas do app (quadros e tabelas). A arrumação é a mesma em todas: a busca ocupa a primeira linha quando falta espaço, e filtros, forma de ver e
// visões cabem juntos na segunda, mesmo no celular.

/** A busca da barra: linha inteira em tela estreita, ao lado dos botões quando cabe. */
export function BoardSearch(props: Omit<ComponentProps<typeof SearchInput>, "className">) {
  return (
    <SearchInput
      {...props}
      className="w-full @2xl/page:w-auto @2xl/page:max-w-80 @2xl/page:min-w-48 @2xl/page:flex-1"
    />
  );
}

/** O botão "Filtros", com quantos estão ligados; o painel abre em balão no monitor e em gaveta no celular. */
export function FiltersButton({ count, children }: { count: number; children: ReactNode }) {
  return (
    <ResponsivePopover
      title="Filtros"
      doneLabel="Ver resultado"
      trigger={<Button variant="outline" data-help="board.filters" />}
      triggerContent={
        <>
          <ListFilterIcon data-icon="inline-start" />
          Filtros
          {count > 0 ? (
            <Badge className="ml-0.5 tabular-nums" aria-label={`${count} ligados`}>
              {count}
            </Badge>
          ) : null}
        </>
      }
    >
      <Suspense fallback={<Skeleton className="h-64 w-full md:w-80" />}>{children}</Suspense>
    </ResponsivePopover>
  );
}

export type BoardView = "board" | "table";

/** Quadro ou tabela. Em tela estreita fica só com os ícones (o nome continua para leitores de tela). */
export function BoardViewToggle({
  value,
  onValueChange,
}: {
  value: BoardView;
  onValueChange: (view: BoardView) => void;
}) {
  return (
    <SegmentedControl
      label="Forma de ver"
      value={value}
      onValueChange={onValueChange}
      options={[
        {
          value: "board",
          label: (
            <span className="flex items-center gap-1.5">
              <KanbanIcon className="size-4" aria-hidden="true" />
              <span className="sr-only @3xl/page:not-sr-only">Quadro</span>
            </span>
          ),
        },
        {
          value: "table",
          label: (
            <span className="flex items-center gap-1.5">
              <TableIcon className="size-4" aria-hidden="true" />
              <span className="sr-only @3xl/page:not-sr-only">Tabela</span>
            </span>
          ),
        },
      ]}
    />
  );
}
