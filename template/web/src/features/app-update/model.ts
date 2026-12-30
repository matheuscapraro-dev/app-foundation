// Saber se o app aberto ficou para trás de um deploy. Regra pura; quem pergunta e avisa é o hook.

/** Lê a resposta de `version.json` (ver vite/app-version.ts); outra coisa (página de erro) não é versão. */
export function parsePublishedVersion(body: unknown): string | null {
  if (typeof body !== "object" || body === null) return null;
  const { version } = body as { version?: unknown };
  return typeof version === "string" && version.length > 0 ? version : null;
}

/** Há versão nova quando a publicada existe e é outra. Sem versão na página (desenvolvimento), nunca. */
export function hasNewVersion(current: string | null, published: string | null): boolean {
  return current !== null && published !== null && current !== published;
}

/**
 * Depois de um deploy, os pedaços antigos das telas somem do servidor e abrir uma tela ainda não
 * visitada falha. O app recarrega sozinho, mas no máximo uma vez por minuto: se a falha vier de
 * outra coisa (sem internet), recarregar em sequência só piora.
 */
export const CHUNK_RELOAD_INTERVAL_MS = 60_000;

export function shouldReloadAfterChunkError(lastReloadAt: number | null, now: number): boolean {
  return lastReloadAt === null || now - lastReloadAt >= CHUNK_RELOAD_INTERVAL_MS;
}
