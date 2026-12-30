// A consulta da trilha de auditoria, pelas rotas da plataforma (0.49 ou mais nova). Só leitura: quem
// grava é o backend, sozinho, a cada mudança.
import { infiniteQueryOptions, keepPreviousData, queryOptions } from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";
import type {
  AuditLogFilters,
  AuditSlice,
  AuditSummary,
  AuditTarget,
} from "@foundation/app-shell/audit/types";

/** De quem é a trilha: de um registro (com o que pertence a ele) ou, sem alvo, da empresa inteira. */
export type AuditScope = { target?: AuditTarget; filters?: AuditLogFilters };

export const auditKeys = {
  all: ["audit"] as const,
  trail: (scope: AuditScope) => ["audit", "trail", scope.target ?? null, scope.filters ?? {}] as const,
  summary: (scope: AuditScope) => ["audit", "summary", scope.target ?? null, scope.filters ?? {}] as const,
};

const sliceSize = 40;

/** O dia seguinte, para o fim do período incluir o dia inteiro. */
function dayAfter(day: string): string {
  const date = new Date(`${day}T00:00:00`);
  date.setDate(date.getDate() + 1);
  return date.toISOString();
}

function queryOf({ target, filters = {} }: AuditScope): URLSearchParams {
  const query = new URLSearchParams();
  const set = (name: string, value: string | undefined) => {
    if (value) {
      query.set(name, value);
    }
  };
  set("entityType", target?.entityType ?? filters.entityType);
  set("entityId", target?.entityId);
  set("parts", filters.parts?.join(","));
  set("operation", filters.operation);
  set("actorId", filters.actorId);
  set("search", filters.search?.trim());
  // O dia é o da pessoa: vai como instante, no fuso dela.
  set("from", filters.from ? new Date(`${filters.from}T00:00:00`).toISOString() : undefined);
  set("to", filters.to ? dayAfter(filters.to) : undefined);
  return query;
}

/**
 * A trilha em fatias, da mudança mais nova para a mais antiga. O servidor não conta o total: cada
 * fatia custa o mesmo, por maior que a trilha seja. Ao fechar a tela, as fatias saem da memória: quem
 * reabre confere o que acabou de acontecer, e não relê tudo o que já tinha rolado.
 */
export const auditTrailOptions = (scope: AuditScope) =>
  infiniteQueryOptions({
    queryKey: auditKeys.trail(scope),
    queryFn: ({ pageParam, signal }) => {
      const query = queryOf(scope);
      query.set("limit", String(sliceSize));
      if (pageParam) {
        query.set("cursor", pageParam);
      }
      return apiRequest<AuditSlice>("GET", `/api/v1/audit/trail?${query}`, { signal });
    },
    initialPageParam: "",
    getNextPageParam: (last) => last.next ?? undefined,
    // Ao trocar o filtro, a lista anterior fica (esmaecida) até a nova chegar: nada de piscar.
    placeholderData: keepPreviousData,
    staleTime: 30_000,
    gcTime: 0,
  });

/** O resumo da trilha: quantas linhas, de que tipos e de quem. Uma chamada leve, sem as linhas. */
export const auditSummaryOptions = (scope: AuditScope) =>
  queryOptions({
    queryKey: auditKeys.summary(scope),
    queryFn: ({ signal }) =>
      apiRequest<AuditSummary>("GET", `/api/v1/audit/summary?${queryOf(scope)}`, { signal }),
    staleTime: 30_000,
    gcTime: 0,
  });
