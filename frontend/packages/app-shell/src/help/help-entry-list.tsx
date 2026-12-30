import { ChevronRightIcon } from "lucide-react";
import { KIND_LABELS, type HelpEntry } from "@foundation/app-shell/help/model";

const DAY = new Intl.DateTimeFormat("pt-BR", { day: "numeric", month: "long", timeZone: "UTC" });

type HelpEntryListProps = {
  entries: readonly HelpEntry[];
  onOpen: (id: string) => void;
  /** O que dizer quando não há nada (vazio: não mostra nada). */
  empty: string;
  /** Mostra o tipo (nos resultados da busca, que misturam tudo). */
  showKind?: boolean;
  /** Mostra o dia (nas novidades). */
  showDate?: boolean;
};

/** Uma lista de artigos da ajuda: título, resumo e, se pedido, o tipo ou o dia. Cada item abre o artigo. */
export function HelpEntryList({ entries, onOpen, empty, showKind, showDate }: HelpEntryListProps) {
  if (entries.length === 0) {
    return empty ? <p className="text-sm text-muted-foreground">{empty}</p> : null;
  }

  return (
    <ul className="-mx-2 flex flex-col">
      {entries.map((entry) => (
        <li key={entry.id}>
          <button
            type="button"
            onClick={() => onOpen(entry.id)}
            className="group flex w-full items-start gap-2 rounded-lg px-2 py-2 text-left outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:py-3"
          >
            <span className="flex min-w-0 flex-1 flex-col gap-0.5">
              <span className="text-sm font-medium">{entry.title}</span>
              <span className="line-clamp-2 text-xs text-muted-foreground">{entry.summary}</span>
              {showKind || (showDate && entry.date) ? (
                <span className="text-xs text-muted-foreground">
                  {showKind ? KIND_LABELS[entry.kind] : null}
                  {showDate && entry.date ? DAY.format(new Date(`${entry.date}T00:00:00Z`)) : null}
                </span>
              ) : null}
            </span>
            <ChevronRightIcon className="mt-0.5 size-4 shrink-0 text-muted-foreground" aria-hidden />
          </button>
        </li>
      ))}
    </ul>
  );
}
