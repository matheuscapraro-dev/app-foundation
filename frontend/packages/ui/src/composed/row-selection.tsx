import { XIcon } from "lucide-react";
import type { ReactNode } from "react";
import { createPortal } from "react-dom";
import { Button } from "@foundation/ui/components/button";
import { Checkbox } from "@foundation/ui/components/checkbox";
import { TableCell, TableHead } from "@foundation/ui/components/table";
import type { RowSelection } from "@foundation/ui/hooks/use-row-selection";
import { cn } from "@foundation/ui/lib/utils";

/** O cabeçalho da coluna de marcar: marca ou desmarca todas as linhas à vista. */
export function SelectionHead({
  selection,
  label = "Marcar todas as linhas",
  className,
}: {
  selection: RowSelection;
  label?: string;
  className?: string;
}) {
  return (
    <TableHead className={cn("w-10", className)}>
      <Checkbox
        aria-label={label}
        checked={selection.page === "all"}
        indeterminate={selection.page === "some"}
        onCheckedChange={selection.togglePage}
      />
    </TableHead>
  );
}

/** A célula de marcar de uma linha. O clique não chega à linha, que costuma abrir o registro. */
export function SelectionCell({
  selection,
  id,
  label,
  disabled,
  className,
}: {
  selection: RowSelection;
  id: string;
  /** O que a pessoa está marcando, para leitores de tela ("Marcar ORC-0012"). */
  label: string;
  /** Linha em que nenhuma ação em lote vale; fica com a caixa apagada. */
  disabled?: boolean;
  className?: string;
}) {
  return (
    <TableCell className={cn("w-10", className)} onClick={(event) => event.stopPropagation()}>
      <Checkbox
        aria-label={label}
        checked={selection.has(id)}
        disabled={disabled}
        onCheckedChange={() => selection.toggle(id)}
      />
    </TableCell>
  );
}

type SelectionBarProps = {
  selection: RowSelection;
  /** O nome do que está marcado: `{ one: "cotação", many: "cotações" }`. */
  noun: { one: string; many: string };
  /** Os botões das ações. */
  children: ReactNode;
  className?: string;
};

/**
 * A barra das ações em lote: quantas linhas estão marcadas, o que dá para fazer com elas e desmarcar. Só aparece
 * com algo marcado e flutua no pé da janela, sem ocupar lugar na página: se empurrasse a lista, o clique
 * seguinte cairia na linha errada. Mora no `body` porque um ancestral com container query ou transform
 * prenderia o `fixed` dentro dele; a `Page` abre espaço no fim para a última linha não ficar embaixo dela.
 */
export function SelectionBar({ selection, noun, children, className }: SelectionBarProps) {
  const count = selection.selected.length;
  if (count === 0) {
    return null;
  }

  return createPortal(
    <div
      role="toolbar"
      aria-label={`Ações em ${noun.many}`}
      data-slot="selection-bar"
      className={cn(
        "fixed inset-x-4 bottom-[calc(var(--app-bottom-nav-height,0px)+1rem)] z-40 mx-auto flex w-fit max-w-[calc(100vw-2rem)] flex-wrap items-center gap-2 rounded-xl border bg-popover px-3 py-2 text-popover-foreground shadow-lg transition-[opacity,translate] duration-(--duration-normal) starting:translate-y-4 starting:opacity-0",
        className,
      )}
    >
      <span className="text-sm font-medium" aria-live="polite">
        {count} {count === 1 ? noun.one : noun.many}
      </span>
      {children}
      <Button variant="ghost" size="sm" onClick={selection.clear}>
        <XIcon data-icon="inline-start" />
        Desmarcar
      </Button>
    </div>,
    document.body,
  );
}
