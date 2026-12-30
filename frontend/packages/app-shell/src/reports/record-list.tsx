import type { ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

export type RecordListItem = {
  id: string;
  title: string;
  /** A linha de baixo: de quem é, a situação. */
  detail: string;
  /** O número à direita, já escrito ("R$ 12 mil"). */
  value: string;
  /** O que fica embaixo do número: quando fechou, para quando estava previsto. */
  note?: string;
  /** A nota pede ação (prazo vencido). */
  warning?: boolean;
};

/** O que o link do app recebe para a linha inteira ser o alvo do clique. */
export type RecordLinkProps = { className: string; children: ReactNode };

/** Os registros por trás de um número, cada um com o atalho para abrir. O link é do app, que conhece as rotas. */
export function RecordList({
  items,
  link,
}: {
  items: readonly RecordListItem[];
  link: (id: string, props: RecordLinkProps) => ReactNode;
}) {
  return (
    <ul className="-mx-2 grid grid-cols-1 gap-1">
      {items.map((item) => (
        <li key={item.id}>
          {link(item.id, {
            className:
              "flex items-center gap-3 rounded-md px-2 py-2 outline-none hover:bg-muted/60 focus-visible:ring-3 focus-visible:ring-ring/50",
            children: (
              <>
                <span className="min-w-0 flex-1">
                  <span className="block truncate text-sm font-medium">{item.title}</span>
                  <span className="block truncate text-xs text-muted-foreground">{item.detail}</span>
                </span>
                <span className="grid shrink-0 justify-items-end text-xs">
                  <span className="tabular-nums">{item.value}</span>
                  {item.note ? (
                    <span className={cn(item.warning ? "text-warning" : "text-muted-foreground")}>
                      {item.note}
                    </span>
                  ) : null}
                </span>
              </>
            ),
          })}
        </li>
      ))}
    </ul>
  );
}
