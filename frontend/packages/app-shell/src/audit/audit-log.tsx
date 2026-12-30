import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";
import { auditSummaryOptions, auditTrailOptions } from "@foundation/app-shell/audit/api";
import { AuditEntries } from "@foundation/app-shell/audit/audit-entries";
import { ActorFilter } from "@foundation/app-shell/audit/audit-filters";
import { entityLabel } from "@foundation/app-shell/audit/model";
import type {
  AuditDictionary,
  AuditEntry,
  AuditLogFilters,
  AuditOperation,
} from "@foundation/app-shell/audit/types";
import { DateRangePicker, type DateRangeValue } from "@foundation/ui/composed/date-range-picker";
import { FilterPills } from "@foundation/ui/composed/filter-pills";
import { SearchInput } from "@foundation/ui/composed/search-input";
import { SelectBox } from "@foundation/ui/composed/select-box";

type AuditLogProps = {
  dictionary: AuditDictionary;
  /** Os tipos oferecidos no filtro, pelo nome estável; sem isto, os de `dictionary.entities`. */
  entityTypes?: readonly string[];
  /** O filtro com que a tela abre (as exclusões, quando ela é o lugar de restaurar). */
  initialOperation?: AuditOperation;
  /** O que dá para fazer a partir de uma linha (restaurar o que foi excluído). */
  actions?: (entry: AuditEntry) => ReactNode;
};

type OperationFilter = AuditOperation | "all";

const operations: { value: OperationFilter; label: string }[] = [
  { value: "all", label: "Tudo" },
  { value: "Deleted", label: "Exclusões" },
  { value: "Restored", label: "Restaurações" },
  { value: "Updated", label: "Alterações" },
  { value: "Created", label: "Criações" },
  { value: "Action", label: "Ações" },
];

const emptyTitles: Partial<Record<OperationFilter, string>> = {
  Deleted: "Nenhuma exclusão registrada",
  Restored: "Nenhuma restauração registrada",
};

/**
 * A auditoria geral do app: tudo o que mudou na empresa, da mudança mais nova para a mais antiga, com
 * busca pelo nome do registro, filtro por operação, por tipo, por pessoa e por período. É onde aparece
 * o que foi excluído (o registro não tem mais tela para abrir a gaveta) e, se o app der a ação, onde se
 * restaura. Ponha dentro de uma superfície (`Card` ou `surface`) da página do app.
 */
export function AuditLog({ dictionary, entityTypes, initialOperation, actions }: AuditLogProps) {
  const [operation, setOperation] = useState<OperationFilter>(initialOperation ?? "all");
  const [entityType, setEntityType] = useState<string | null>(null);
  const [actorId, setActorId] = useState<string | null>(null);
  const [period, setPeriod] = useState<DateRangeValue>({});
  const [search, setSearch] = useState("");
  const filters: AuditLogFilters = {
    ...(operation === "all" ? {} : { operation }),
    ...(entityType ? { entityType } : {}),
    ...(actorId ? { actorId } : {}),
    ...(period.from ? { from: period.from } : {}),
    ...(period.to ? { to: period.to } : {}),
    ...(search ? { search } : {}),
  };
  const trail = useInfiniteQuery(auditTrailOptions({ filters }));
  // Quem aparece no período: o filtro por pessoa não lista a equipe inteira, só quem fez algo.
  const summary = useQuery(
    auditSummaryOptions({
      filters: { ...(period.from ? { from: period.from } : {}), ...(period.to ? { to: period.to } : {}) },
    }),
  );
  const types = entityTypes ?? Object.keys(dictionary.entities ?? {});
  const filtered = operation !== "all" || entityType || actorId || period.from || period.to || search;

  return (
    <div className="@container/audit grid gap-4">
      <div className="grid gap-3">
        <SearchInput
          value={search}
          onCommit={setSearch}
          label="Buscar na auditoria"
          placeholder="Buscar pelo nome do registro ou de quem fez"
        />
        <FilterPills label="Operação" value={operation} onValueChange={setOperation} options={operations} />
        <div className="flex flex-wrap items-center gap-2">
          {types.length > 0 ? (
            <SelectBox
              aria-label="Tipo de registro"
              width="auto"
              size="sm"
              clearable
              searchable={types.length > 8}
              placeholder="Todos os tipos"
              value={entityType}
              onValueChange={setEntityType}
              options={types.map((type) => ({ value: type, label: entityLabel(type, dictionary) }))}
            />
          ) : null}
          <ActorFilter
            actors={summary.data?.actors ?? []}
            value={actorId}
            onValueChange={setActorId}
            dictionary={dictionary}
          />
          <DateRangePicker
            aria-label="Período"
            placeholder="Qualquer data"
            size="sm"
            clearable
            value={period}
            onChange={setPeriod}
          />
        </div>
      </div>
      <AuditEntries
        trail={trail}
        dictionary={dictionary}
        emptyTitle={
          filtered
            ? (emptyTitles[operation] ?? "Nada registrado com este filtro")
            : "Nenhuma mudança registrada"
        }
        emptyDescription={
          search || actorId || period.from || period.to
            ? "Tente outra busca, outra pessoa ou outro período."
            : "A auditoria guarda o que acontece a partir do dia em que foi ligada."
        }
        actions={actions}
      />
    </div>
  );
}
