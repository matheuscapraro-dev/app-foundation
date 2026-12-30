// Os registros que a pessoa abriu há pouco, guardados neste navegador por app e por empresa. A paleta
// mostra a lista com o campo vazio: voltar ao pedido de agora há pouco não pede digitar nada.
import { createSmallStore, useStoreValue } from "@foundation/app-shell/lib/store";

export type RecentRecord = {
  /** O tipo da fonte (`order`, `quote`). */
  kind: string;
  /** O nome curto do tipo ("Pedido"); quem foi guardado antes de existir fica sem. */
  label?: string;
  id: string;
  title: string;
  subtitle?: string;
  /** O caminho no front do app. */
  path: string;
};

const LIMIT = 8;
const PREFIX = "foundation:recent-records:";

// Só para avisar quem está lendo que a lista mudou; a lista em si mora no localStorage.
const changes = createSmallStore({ version: 0 });

const keyOf = (scope: string) => `${PREFIX}${scope}`;

const isRecord = (value: unknown): value is RecentRecord =>
  typeof value === "object" &&
  value !== null &&
  typeof (value as RecentRecord).kind === "string" &&
  typeof (value as RecentRecord).id === "string" &&
  typeof (value as RecentRecord).title === "string" &&
  typeof (value as RecentRecord).path === "string";

/** A lista guardada; navegador sem armazenamento (modo privado, cota) ou valor estragado contam como vazia. */
export function readRecentRecords(scope: string): RecentRecord[] {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(keyOf(scope)) ?? "[]");
    return Array.isArray(parsed) ? parsed.filter(isRecord).slice(0, LIMIT) : [];
  } catch {
    return [];
  }
}

/** Põe o registro no topo da lista (sem repetir) e guarda só os últimos. */
export function rememberRecentRecord(scope: string, record: RecentRecord): void {
  const next = [
    record,
    ...readRecentRecords(scope).filter((other) => other.kind !== record.kind || other.id !== record.id),
  ].slice(0, LIMIT);
  try {
    localStorage.setItem(keyOf(scope), JSON.stringify(next));
  } catch {
    // Sem armazenamento, a busca segue funcionando; só não há "abertos há pouco".
  }
  changes.set((current) => ({ version: current.version + 1 }));
}

/** A lista, relida quando alguém guarda um registro. */
export function useRecentRecords(scope: string): RecentRecord[] {
  useStoreValue(changes, (state) => state.version);
  return readRecentRecords(scope);
}
