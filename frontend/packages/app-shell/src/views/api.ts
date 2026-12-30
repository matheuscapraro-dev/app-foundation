// As visões salvas de uma lista (Foundation.Views, rotas em /api/v1/saved-views): a lista (da
// equipe e da pessoa) e as ações. Visões não mudam pelo stream: quem muda é a própria pessoa, que relê.
import { queryOptions, useMutation, useQueryClient } from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";

const BASE = "/api/v1/saved-views";

/** Uma visão salva. `query`: os parâmetros da tela, como no endereço (sem o "?"). */
export type SavedView = {
  id: string;
  board: string;
  name: string;
  query: string;
  /** Da equipe (todos veem) ou só de quem criou. */
  shared: boolean;
  /** Quem vê criou (visão pessoal). */
  mine: boolean;
};

export const viewKeys = {
  all: ["saved-views"] as const,
  list: (board: string) => ["saved-views", board] as const,
};

export const savedViewsOptions = (board: string) =>
  queryOptions({
    queryKey: viewKeys.list(board),
    queryFn: ({ signal }) =>
      apiRequest<SavedView[]>("GET", `${BASE}?board=${encodeURIComponent(board)}`, { signal }),
    staleTime: 60_000,
  });

function useViewMutation<Input, Output>(run: (input: Input) => Promise<Output>, silent = false) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    meta: silent ? { silent: true } : undefined,
    onSettled: () => queryClient.invalidateQueries({ queryKey: viewKeys.all }),
  });
}

/** Salvar passa por formulário: o erro (nome, permissão) aparece nele. */
export const useCreateSavedView = () =>
  useViewMutation(
    (body: { board: string; name: string; query: string; shared: boolean }) =>
      apiRequest<SavedView>("POST", BASE, { body }),
    true,
  );

export const useUpdateSavedView = () =>
  useViewMutation(({ id, ...body }: { id: string; name: string; query: string }) =>
    apiRequest<SavedView>("PUT", `${BASE}/${id}`, { body }),
  );

export const useRemoveSavedView = () =>
  useViewMutation((id: string) => apiRequest<void>("DELETE", `${BASE}/${id}`));
