import { ApiError, ErrorCode, type ProblemBody } from "@foundation/app-shell/http/errors";

let baseUrl = "";

/**
 * Onde a API do app mora. Chame uma vez, antes da primeira requisição (o app costuma chamar junto
 * com a configuração do cliente gerado dele, com o mesmo endereço).
 *
 * - Vazio usa a própria origem da página (`/api/...`), que é o caso com proxy na frente; uma URL
 *   absoluta (`https://api.dominio`) é o caso do front e da API em subdomínios diferentes.
 */
export function configureShellApi({ baseUrl: url = "" }: { baseUrl?: string } = {}): void {
  baseUrl = url.replace(/\/$/, "");
}

/** Endereço completo de um caminho da API, para o que o navegador abre direto (o começo do login). */
export function apiUrl(path: string): string {
  return `${baseUrl}${path}`;
}

type RequestOptions = { body?: unknown; signal?: AbortSignal };

/**
 * Uma chamada à API com o cookie de sessão (`credentials: "include"`), JSON nos dois sentidos e
 * qualquer falha virando `ApiError` (sem rede: status 0). Resposta sem corpo vira `undefined`.
 */
export async function apiRequest<T>(
  method: string,
  path: string,
  { body, signal }: RequestOptions = {},
): Promise<T> {
  let response: Response;
  try {
    response = await fetch(apiUrl(path), {
      method,
      credentials: "include",
      signal,
      headers:
        body === undefined
          ? { Accept: "application/json" }
          : { Accept: "application/json", "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch (error) {
    // Cancelamento não é erro de rede: sobe como veio, para a consulta saber que foi cancelada.
    if (error instanceof DOMException && error.name === "AbortError") {
      throw error;
    }
    throw new ApiError(0, { code: ErrorCode.Network });
  }

  const text = await response.text();
  const parsed: unknown = text ? safeJson(text) : undefined;
  if (!response.ok) {
    throw new ApiError(
      response.status,
      parsed !== null && typeof parsed === "object" ? (parsed as ProblemBody) : {},
    );
  }

  return parsed as T;
}

function safeJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return undefined;
  }
}
