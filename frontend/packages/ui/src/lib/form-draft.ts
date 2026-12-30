// O rascunho de um formulário longo, guardado neste aparelho enquanto não é salvo. Fechar a aba,
// recarregar a página ou cair a sessão no meio não leva o trabalho junto: na volta, a tela oferece
// retomar. Aqui fica só o que não depende do React (ler, gravar, vencer), para ser provado sozinho.

const PREFIX = "foundation.form-draft.";

/** Rascunho mais velho que isso some: o registro por trás dele já deve ter mudado. */
export const DRAFT_MAX_AGE_DAYS = 7;

const DAY_MS = 24 * 60 * 60 * 1000;

export type StoredDraft<T> = { value: T; savedAt: Date };

type Envelope = { v: unknown; at: number };

function isEnvelope(raw: unknown): raw is Envelope {
  return typeof raw === "object" && raw !== null && "v" in raw && typeof (raw as Envelope).at === "number";
}

function expired(savedAt: number, now: number) {
  return now - savedAt > DRAFT_MAX_AGE_DAYS * DAY_MS;
}

/**
 * O rascunho guardado nessa chave, já conferido por `parse` (devolve `null` para o que não serve mais:
 * formato antigo, valor que a tela não entende). Vencido ou inválido, é apagado.
 */
export function readDraft<T>(
  key: string,
  parse: (raw: unknown) => T | null,
  now = Date.now(),
): StoredDraft<T> | null {
  try {
    const raw: unknown = JSON.parse(localStorage.getItem(PREFIX + key) ?? "null");
    if (raw === null) return null;
    const value = isEnvelope(raw) && !expired(raw.at, now) ? parse(raw.v) : null;
    if (value === null) {
      localStorage.removeItem(PREFIX + key);
      return null;
    }
    return { value, savedAt: new Date((raw as Envelope).at) };
  } catch {
    return null;
  }
}

/** Grava o rascunho; `null` apaga. */
export function writeDraft(key: string, value: unknown, now = Date.now()) {
  try {
    if (value === null) localStorage.removeItem(PREFIX + key);
    else localStorage.setItem(PREFIX + key, JSON.stringify({ v: value, at: now } satisfies Envelope));
  } catch {
    // Sem localStorage (modo privado restrito, cota cheia): o rascunho vale só com a página aberta.
  }
}

/** Apaga os rascunhos vencidos de todas as telas (uma vez por carga do app basta). */
export function sweepDrafts(now = Date.now()) {
  try {
    const stale: string[] = [];
    for (let index = 0; index < localStorage.length; index++) {
      const key = localStorage.key(index);
      if (!key?.startsWith(PREFIX)) continue;
      const raw: unknown = JSON.parse(localStorage.getItem(key) ?? "null");
      if (!isEnvelope(raw) || expired(raw.at, now)) stale.push(key);
    }
    for (const key of stale) localStorage.removeItem(key);
  } catch {
    // Nada a limpar onde não há onde guardar.
  }
}

/** "há 5 min", "há 2 h", "ontem", "há 3 dias": quando o rascunho foi guardado. */
export function draftAge(savedAt: Date, now = new Date()): string {
  const minutes = Math.max(0, Math.round((now.getTime() - savedAt.getTime()) / 60_000));
  if (minutes < 1) return "agora há pouco";
  if (minutes < 60) return `há ${minutes} min`;
  const hours = Math.round(minutes / 60);
  if (hours < 24) return `há ${hours} h`;
  const days = Math.round(hours / 24);
  return days === 1 ? "ontem" : `há ${days} dias`;
}
