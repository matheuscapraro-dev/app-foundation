import { actorLabel } from "@foundation/app-shell/audit/model";
import type { AuditDictionary, AuditSummary } from "@foundation/app-shell/audit/types";
import { SelectBox } from "@foundation/ui/composed/select-box";

type ActorFilterProps = {
  /** Quem aparece na trilha (do resumo): só eles entram na lista, com quantas linhas cada um. */
  actors: AuditSummary["actors"];
  value: string | null;
  onValueChange: (actorId: string | null) => void;
  dictionary: AuditDictionary;
};

/** "Quem fez": o filtro por pessoa, só com quem de fato aparece na trilha. */
export function ActorFilter({ actors, value, onValueChange, dictionary }: ActorFilterProps) {
  // Só quem tem id filtra (a pessoa, e o agente ou o app que agiu a pedido dela).
  const people = new Map<string, { label: string; count: number }>();
  for (const { actor, count } of actors) {
    if (actor.id) {
      const known = people.get(actor.id);
      people.set(actor.id, {
        label: known?.label ?? actor.name ?? actorLabel(actor, dictionary),
        count: (known?.count ?? 0) + count,
      });
    }
  }
  if (people.size === 0) {
    return null;
  }
  return (
    <SelectBox
      aria-label="Quem fez"
      width="auto"
      size="sm"
      clearable
      searchable={people.size > 8}
      placeholder="Todas as pessoas"
      value={value}
      onValueChange={onValueChange}
      options={[...people].map(([id, person]) => ({ value: id, label: `${person.label} (${person.count})` }))}
    />
  );
}
