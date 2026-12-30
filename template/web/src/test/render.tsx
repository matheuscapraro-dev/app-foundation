// Monta o app INTEIRO (roteador, cache, casca) contra a rede de mentira. É o que prova "abriu e
// funciona de ponta a ponta na tela", não um componente isolado.
import { createMemoryHistory } from "@tanstack/react-router";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { App } from "@/app/app";
import { createApp } from "@/app/create-app";
import { createFakeStream, type FakeStream } from "./stream";

export function renderApp(path = "/", { stream = createFakeStream() }: { stream?: FakeStream } = {}) {
  const history = createMemoryHistory({ initialEntries: [path] });
  const app = createApp({ history, openStream: stream.open });

  // Sem novas tentativas: uma falha simulada aparece na hora, não depois da espera entre tentativas.
  app.queryClient.setDefaultOptions({
    queries: { ...app.queryClient.getDefaultOptions().queries, retry: false },
    mutations: { retry: false },
  });

  const user = userEvent.setup();
  const result = render(<App app={app} />);

  return {
    ...result,
    ...app,
    user,
    /** O stream de mentira: `fakeStream.emit("notification.created", ...)` simula outra pessoa agindo. */
    fakeStream: stream,
    /** O endereço atual, com a busca: "/contacts?q=ana". */
    location: () => history.location.href,
  };
}

/** Espera a área logada abrir e devolve o título da tela. */
export function findScreenTitle(name: string | RegExp) {
  return screen.findByRole("heading", { name, level: 1 }, { timeout: 3000 });
}
