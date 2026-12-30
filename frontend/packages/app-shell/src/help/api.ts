// O que a ajuda guarda no servidor (Foundation.Help, rotas em /api/v1/help): os primeiros passos
// e o que a ajuda lembra de quem está logado (o cartão fechado, a última novidade vista).
import { queryOptions, useMutation, useQueryClient } from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";

export type SetupScope = "Company" | "Personal";

/** Um passo: pronto pelos dados; `canDo` diz se quem vê pode fazer (senão é de quem administra). */
export type SetupStep = {
  id: string;
  scope: SetupScope;
  title: string;
  description: string;
  href: string;
  done: boolean;
  canDo: boolean;
};

export type SetupProgress = { steps: SetupStep[]; done: number; total: number };

export type HelpStateValue = { setupCardDismissed: boolean; lastSeenNews: string | null };

export const helpKeys = {
  setup: ["help", "setup"] as const,
  state: ["help", "state"] as const,
};

/**
 * Os primeiros passos, relidos sempre que a tela que os mostra abre ou a pessoa volta para a aba (o
 * passo feito por outro caminho aparece pronto).
 */
export const setupProgressOptions = queryOptions({
  queryKey: helpKeys.setup,
  queryFn: ({ signal }) => apiRequest<SetupProgress>("GET", "/api/v1/help/setup", { signal }),
  staleTime: 0,
});

/** O cartão fechado e a última novidade vista; só muda por esta pessoa. */
export const helpStateOptions = queryOptions({
  queryKey: helpKeys.state,
  queryFn: ({ signal }) => apiRequest<HelpStateValue>("GET", "/api/v1/help/state", { signal }),
  staleTime: Infinity,
});

export type UpdateHelpState = { dismissSetupCard?: boolean; lastSeenNews?: string };

/** Fecha o cartão de primeiros passos e/ou registra a novidade vista; a tela muda na hora. */
export function useUpdateHelpState() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body: UpdateHelpState) => apiRequest<HelpStateValue>("PUT", "/api/v1/help/state", { body }),
    onMutate: async (body) => {
      await queryClient.cancelQueries({ queryKey: helpKeys.state });
      queryClient.setQueryData<HelpStateValue>(helpKeys.state, (data) =>
        data
          ? {
              setupCardDismissed: data.setupCardDismissed || body.dismissSetupCard === true,
              lastSeenNews:
                body.lastSeenNews && (!data.lastSeenNews || body.lastSeenNews > data.lastSeenNews)
                  ? body.lastSeenNews
                  : data.lastSeenNews,
            }
          : data,
      );
    },
    onSuccess: (state) => queryClient.setQueryData(helpKeys.state, state),
  });
}
