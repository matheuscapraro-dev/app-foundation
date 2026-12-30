// A rede de mentira (MSW): uma API pequena em memória, com as mesmas rotas e os mesmos formatos
// de erro da API de verdade. Cada prova começa com o estado de `resetBackend()` e muda só o que
// interessa (`backend.me = null`, `server.use(...)`); o que a tela pediu fica em `requests`.
import { setupServer } from "msw/node";
import { problem, requests, resetState, backend, type RecordedRequest } from "./backend";
import { END_SESSION, handlers } from "./handlers";

export { backend, END_SESSION, handlers, problem, requests, type RecordedRequest };

/** As requisições que a tela fez para um método e caminho. */
export const requestsTo = (method: string, path: string) =>
  requests.filter((request) => request.method === method && request.path === path);

/** Volta a API de mentira ao estado inicial. Roda antes de cada prova. */
export const resetBackend = resetState;

export const server = setupServer(...handlers);

// Registra tudo que a tela pede, para a prova conferir depois.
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
