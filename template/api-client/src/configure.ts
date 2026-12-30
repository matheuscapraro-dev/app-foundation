import { configureShellApi } from "@foundation/app-shell/http/client";
import { toApiError } from "./errors";
import { client } from "./generated/client.gen";

let configured = false;

/**
 * Prepara o cliente gerado para o app. Chame uma vez, antes da primeira requisição.
 *
 * - `baseUrl` vazio usa a própria origem da página (`/api/...`), que é o caso com proxy na frente;
 *   uma URL absoluta (`https://api.dominio`) é o caso do front e da API em subdomínios diferentes.
 * - O cookie de sessão vai junto em toda chamada (`credentials: "include"`).
 * - Qualquer falha vira `ApiError` lançado: quem chama trata erro em um lugar só.
 */
export function configureApiClient({ baseUrl = "" }: { baseUrl?: string } = {}): void {
  // As telas de conta e equipe da plataforma chamam a mesma API, pelo cliente da casca.
  configureShellApi({ baseUrl });
  client.setConfig({
    baseUrl: baseUrl.replace(/\/$/, ""),
    credentials: "include",
    throwOnError: true,
  });

  if (!configured) {
    client.interceptors.error.use((error, response) => toApiError(error, response));
    configured = true;
  }
}

/**
 * Endereço completo de um caminho da API, para o que não passa pelo fetch: links que o navegador
 * abre direto (o começo do login com Google ou Microsoft é uma navegação, não uma chamada).
 */
export function apiUrl(path: string): string {
  return `${client.getConfig().baseUrl ?? ""}${path}`;
}
