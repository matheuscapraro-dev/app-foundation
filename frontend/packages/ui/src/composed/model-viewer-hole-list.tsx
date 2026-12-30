import { XIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import type { HoleGroup } from "@foundation/ui/lib/model-holes";
import { formatMm } from "@foundation/ui/lib/model-measure";

type HoleListProps = {
  groups: HoleGroup[];
  /** O furo escolhido agora (índice em `data.holes`), para marcar o grupo dele. */
  selected: number | null;
  onSelect: (hole: number) => void;
  onClose: () => void;
};

/**
 * Os furos da peça, agrupados, para conferir contra o desenho. Escolher um grupo destaca um furo dele na
 * peça e abre o cartão; escolher de novo passa para o próximo furo do grupo. Fica dentro do visualizador
 * (não num balão por cima da página), assim funciona também em tela cheia.
 */
export function HoleList({ groups, selected, onSelect, onClose }: HoleListProps) {
  const total = groups.reduce((sum, group) => sum + group.holes.length, 0);
  return (
    <section
      aria-label="Furos da peça"
      className="pointer-events-auto absolute top-2 left-2 z-10 flex max-h-[calc(100%-1rem)] w-60 max-w-[calc(100%-1rem)] flex-col rounded-lg border bg-popover text-popover-foreground shadow-md"
    >
      <header className="flex items-center gap-2 border-b py-1.5 pr-1.5 pl-3">
        <h3 className="flex-1 text-sm font-medium">{total === 1 ? "1 furo" : `${total} furos`}</h3>
        <Button
          variant="ghost"
          size="icon-sm"
          className="size-6"
          aria-label="Fechar a lista de furos"
          onClick={onClose}
        >
          <XIcon />
        </Button>
      </header>
      <ul className="overflow-y-auto p-1">
        {groups.map((group) => {
          const position = selected === null ? -1 : group.holes.indexOf(selected);
          const next = group.holes[(position + 1) % group.holes.length]!;
          return (
            <li key={group.holes[0]}>
              <button
                type="button"
                aria-pressed={position >= 0}
                onClick={() => onSelect(next)}
                className="flex w-full items-baseline gap-2 rounded-md px-2 py-1.5 text-left text-sm hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none aria-pressed:bg-accent"
              >
                <span className="font-medium tabular-nums">Ø {formatMm(group.diameter)}</span>
                <span className="flex-1 truncate text-xs text-muted-foreground">{detail(group)}</span>
                <span className="text-xs text-muted-foreground tabular-nums">
                  {position >= 0 && group.holes.length > 1
                    ? `${position + 1}/${group.holes.length}`
                    : `× ${group.holes.length}`}
                </span>
              </button>
            </li>
          );
        })}
      </ul>
    </section>
  );
}

/** "passante", "cego · 12,00 mm" ou só a profundidade, quando o motor não soube o tipo. */
function detail(group: HoleGroup): string {
  if (group.through === true) return "passante";
  const depth = formatMm(group.depth);
  return group.through === false ? `cego · ${depth}` : depth;
}
