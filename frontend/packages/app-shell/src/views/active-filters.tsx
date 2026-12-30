import { XIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";

/** Um filtro ligado: o texto da pílula e o que muda na URL para tirá-lo. */
export type FilterChip<Patch> = { key: string; label: string; clear: Patch };

/** O que está ligado numa barra de filtros, em pílulas que se tiram com um clique. */
export function ActiveFilters<Patch>({
  chips,
  onChange,
  onClear,
}: {
  chips: readonly FilterChip<Patch>[];
  onChange: (patch: Patch) => void;
  onClear: () => void;
}) {
  return (
    <ul aria-label="Filtros ligados" className="flex flex-wrap items-center gap-1.5">
      {chips.map((chip) => (
        <li key={chip.key} className="max-w-full">
          <Button
            variant="secondary"
            size="xs"
            className="max-w-full"
            onClick={() => onChange(chip.clear)}
            aria-label={`Tirar o filtro ${chip.label}`}
          >
            <span className="truncate">{chip.label}</span>
            <XIcon data-icon="inline-end" />
          </Button>
        </li>
      ))}
      <li>
        <Button variant="link" size="xs" onClick={onClear}>
          Limpar tudo
        </Button>
      </li>
    </ul>
  );
}
