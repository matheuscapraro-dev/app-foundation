import { type RouterHistory } from "@tanstack/react-router";
import { meOptions, recheckSession } from "@foundation/app-shell/identity/queries";
import { openEventStream, type OpenStream } from "@foundation/app-shell/stream/transport";
import { reactToAppLabelEvents } from "@/features/labels/stream";
import { reactToAppNoteEvents } from "@/features/notes/stream";
import { reactToAppNotificationEvents } from "@/features/notifications/stream";
import { StreamDispatcher } from "@/features/stream/dispatcher";
import { createQueryClient } from "./query-client";
import { createAppRouter, type AppRouter } from "./router";

export interface AppOptions {
  /** As provas passam um histórico em memória; o app de verdade usa o do navegador. */
  history?: RouterHistory;
  /** As provas passam um stream controlado; o app de verdade usa o da API (EventSource). */
  openStream?: OpenStream;
}

/**
 * Monta o que o app tem de único: o cache do servidor, o roteador e o stream de eventos (o tempo real),
 * um conhecendo o outro.
 */
export function createApp({ history, openStream = openEventStream }: AppOptions = {}) {
  const queryClient = createQueryClient({
    // A API recusou a sessão no meio do uso (expirou ou foi revogada): esvazia o cache e leva ao
    // login, guardando onde a pessoa estava. Sem sessão em cache não é "expirou": é a primeira
    // visita, e disso o roteador já cuida.
    onSessionExpired: () => {
      if (queryClient.getQueryData(meOptions.queryKey) === undefined) {
        return;
      }
      const from = router.state.location.href;
      queryClient.clear();
      void router.navigate({ to: "/login", search: { reason: "expired", redirect: from } });
    },
  });

  const router: AppRouter = createAppRouter({ queryClient }, history);

  const stream = new StreamDispatcher(queryClient, openStream, {
    // Conexão recusada pode ser sessão expirada: conferir a sessão aciona o fluxo acima, se for.
    onRefused: () => void recheckSession(queryClient),
  });

  // Cada feature diz o que fazer com os eventos dela. Feature nova com tempo real entra aqui.
  reactToAppNotificationEvents(stream, queryClient, {
    // Quem já olha o que o aviso aponta (o caminho e a busca) não é interrompido.
    currentPath: () => router.state.location.href,
    navigate: (path) => void router.navigate({ href: path }),
  });
  reactToAppNoteEvents(stream, queryClient);
  reactToAppLabelEvents(stream, queryClient);

  return { queryClient, router, stream };
}
