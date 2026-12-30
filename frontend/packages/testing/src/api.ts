import { HttpResponse } from "msw";
import type { SetupServer } from "msw/node";

const TRACE_ID = "0123456789abcdef0123456789abcdef";

/** Uma resposta de erro no formato da API da plataforma: ProblemDetails com `code` e `traceId`. */
export function problem(status: number, code: string, detail: string, errors?: Record<string, string[]>) {
  return HttpResponse.json(
    { status, detail, code, traceId: TRACE_ID, ...(errors ? { errors } : {}) },
    { status, headers: { "content-type": "application/problem+json" } },
  );
}

export const unauthenticated = () => problem(401, "auth.not_authenticated", "Faça login para continuar.");

export const fieldError = (field: string, message: string) =>
  problem(400, "validation.failed", "Um ou mais campos são inválidos.", { [field]: [message] });

export const noContent = () => new HttpResponse(null, { status: 204 });

export interface RecordedRequest {
  method: string;
  path: string;
  search: URLSearchParams;
  /** O corpo JSON (de quem não é GET), quando chega. */
  body: unknown;
}

/**
 * Registra tudo o que a tela pede ao servidor de mentira, na ordem, para a prova conferir depois.
 * `requests` é a mesma lista o tempo todo (o app pode exportá-la); `clear()` esvazia antes de cada prova.
 */
export function recordRequests(server: Pick<SetupServer, "events">) {
  const requests: RecordedRequest[] = [];
  server.events.on("request:start", ({ request }) => {
    const url = new URL(request.url);
    const recorded: RecordedRequest = {
      method: request.method,
      path: url.pathname,
      search: url.searchParams,
      body: undefined,
    };
    requests.push(recorded);
    if (request.method !== "GET") {
      void request
        .clone()
        .json()
        .then((body: unknown) => {
          recorded.body = body;
        })
        .catch(() => undefined);
    }
  });

  return {
    requests,
    /** As requisições que a tela fez para um método e caminho. */
    requestsTo: (method: string, path: string) =>
      requests.filter((request) => request.method === method && request.path === path),
    clear: () => {
      requests.length = 0;
    },
  };
}
