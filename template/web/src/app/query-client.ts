// O cache do servidor. Três regras de UX moram aqui, uma vez, em vez de em cada tela:
//
//  • erro de AÇÃO (salvar, criar, sair) vira aviso na hora. Quem já mostra o erro do seu jeito
//    (um formulário, por exemplo) marca `meta: { silent: true }`;
//  • erro de LEITURA só avisa quando já havia dado na tela (uma releitura em segundo plano que
//    falhou). O primeiro carregamento mostra o erro no lugar do conteúdo, que é onde se olha;
//  • sessão recusada pela API no meio do uso não vira aviso: quem monta o app decide o que fazer
//    (`onSessionExpired` leva ao login).
import { MutationCache, QueryCache, QueryClient } from "@tanstack/react-query";
import { ApiError, ErrorCode } from "@templateapp/api-client";
import { notifyError } from "@foundation/app-shell/lib/notify";

declare module "@tanstack/react-query" {
  interface Register {
    mutationMeta: { silent?: boolean };
    queryMeta: { silent?: boolean };
  }
}

const MAX_RETRIES = 2;

const isSessionRefused = (error: unknown): boolean =>
  error instanceof ApiError && error.code === ErrorCode.NotAuthenticated;

/** Erros 4xx são respostas definitivas; repetir só faz sentido para rede e 5xx. */
function shouldRetry(failureCount: number, error: unknown): boolean {
  if (error instanceof ApiError && error.status >= 400 && error.status < 500) {
    return false;
  }
  return failureCount < MAX_RETRIES;
}

export function createQueryClient({ onSessionExpired }: { onSessionExpired?: () => void } = {}): QueryClient {
  return new QueryClient({
    queryCache: new QueryCache({
      onError: (error, query) => {
        if (isSessionRefused(error)) {
          onSessionExpired?.();
          return;
        }
        if (query.meta?.silent || query.state.data === undefined) {
          return;
        }
        notifyError(error);
      },
    }),
    mutationCache: new MutationCache({
      onError: (error, _variables, _context, mutation) => {
        if (isSessionRefused(error)) {
          onSessionExpired?.();
          return;
        }
        if (!mutation.meta?.silent) {
          notifyError(error);
        }
      },
    }),
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        retry: shouldRetry,
      },
      mutations: { retry: false },
    },
  });
}
