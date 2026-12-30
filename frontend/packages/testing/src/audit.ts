import { http, HttpResponse } from "msw";
import type { AuditEntry } from "@foundation/app-shell/audit/types";
import { problem, unauthenticated } from "@foundation/testing/api";

/**
 * A auditoria na API de mentira. O app passa o objeto de estado dele (com estes campos), para as provas
 * seguirem mudando `backend.auditEntries` e `backend.me = null` como sempre.
 */
export interface AuditState {
  /** `null` = sem sessão (as rotas respondem 401); sem `audit:read`, 403. */
  me: { permissions: readonly string[] } | null;
  /** A trilha, da mudança mais nova para a mais antiga. */
  auditEntries: AuditEntry[];
}

/** Uma linha da trilha: por padrão, a Ana alterou o título do registro `r1`, do tipo `record`. */
export function exampleAuditEntry(overrides: Partial<AuditEntry> = {}): AuditEntry {
  return {
    id: "0199a000-0000-7000-8000-0000000a0001",
    occurredAt: "2026-12-26T14:00:00Z",
    batchId: "0199a000-0000-7000-8000-0000000b0001",
    operation: "Updated",
    action: null,
    entityType: "record",
    entityId: "r1",
    rootType: overrides.entityType ?? "record",
    rootId: overrides.entityId ?? "r1",
    entityLabel: "Registro de exemplo",
    changes: [{ field: "Title", before: "Antes", after: "Depois", masked: false, truncated: false }],
    details: null,
    reason: null,
    actor: { kind: "person", id: "0199a000-0000-7000-8000-0000000000a1", name: "Ana Souza", origin: null },
    ...overrides,
  };
}

/** As linhas que a consulta pede: o registro (com o que pertence a ele) e os filtros da tela. */
function matching(entries: readonly AuditEntry[], request: Request): AuditEntry[] {
  const query = new URL(request.url).searchParams;
  const allows = (name: string, ...values: (string | null)[]) =>
    !query.get(name) || values.includes(query.get(name));
  const parts = query.get("parts")?.split(",");
  const search = query.get("search")?.toLowerCase();
  return entries.filter(
    (entry) =>
      allows("operation", entry.operation) &&
      allows("entityType", entry.entityType, entry.rootType) &&
      allows("entityId", entry.rootId) &&
      allows("actorId", entry.actor.id) &&
      (!parts || parts.includes(entry.entityType)) &&
      (!search ||
        [entry.entityLabel, entry.actor.name].some((text) => text?.toLowerCase().includes(search) === true)),
  );
}

function summary(entries: readonly AuditEntry[]) {
  const types = new Map<string, number>();
  const actors = new Map<string, { actor: AuditEntry["actor"]; count: number }>();
  for (const entry of entries) {
    types.set(entry.entityType, (types.get(entry.entityType) ?? 0) + 1);
    const key = entry.actor.id ?? entry.actor.kind;
    actors.set(key, { actor: entry.actor, count: (actors.get(key)?.count ?? 0) + 1 });
  }
  return {
    total: entries.length,
    types: [...types].map(([entityType, count]) => ({ entityType, count })),
    actors: [...actors.values()],
    first: entries.at(-1)?.occurredAt ?? null,
    last: entries[0]?.occurredAt ?? null,
  };
}

/** As rotas de leitura da auditoria da plataforma (`MapFoundationAudit`): a trilha e o resumo dela. */
export function auditHandlers(state: AuditState) {
  const guarded =
    (reply: (entries: AuditEntry[]) => Response) =>
    ({ request }: { request: Request }) => {
      if (!state.me) return unauthenticated();
      if (!state.me.permissions.includes("audit:read")) {
        return problem(403, "auth.forbidden", "Você não tem permissão para isso.");
      }
      return reply(matching(state.auditEntries, request));
    };
  return [
    http.get(
      "*/api/v1/audit/trail",
      guarded((items) => HttpResponse.json({ items, next: null })),
    ),
    http.get(
      "*/api/v1/audit/summary",
      guarded((entries) => HttpResponse.json(summary(entries))),
    ),
  ];
}
