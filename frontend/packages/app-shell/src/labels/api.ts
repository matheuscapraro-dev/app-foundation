// Consultas e ações do catálogo de etiquetas, pelas rotas da plataforma. O catálogo muda pouco e fica em
// cache; toda mudança relê o catálogo, e o stream (`labels.changed`) relê nas outras telas.
import { queryOptions, useMutation, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";
import type {
  LabelCatalog,
  LabelGroup,
  LabelGroupInput,
  LabelInput,
  LabelItem,
} from "@foundation/app-shell/labels/types";

export const labelKeys = { catalog: ["labels", "catalog"] as const };

export const labelCatalogOptions = queryOptions({
  queryKey: labelKeys.catalog,
  queryFn: ({ signal }) => apiRequest<LabelCatalog>("GET", "/api/v1/labels", { signal }),
  staleTime: 5 * 60_000,
});

/** Relê o catálogo. Os registros do app que mostram etiquetas com nome e cor são do app reler. */
export function invalidateLabels(queryClient: QueryClient): Promise<void> {
  return queryClient.invalidateQueries({ queryKey: labelKeys.catalog });
}

function useLabelMutation<Input, Output>(run: (input: Input) => Promise<Output>, silent = false) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    // Os formulários mostram o erro no campo; o resto cai no aviso padrão do app.
    meta: silent ? { silent: true } : undefined,
    onSettled: () => invalidateLabels(queryClient),
  });
}

/** Etiqueta solta (ou num grupo, com `groupId`); o erro (nome repetido) aparece no próprio campo. */
export const useCreateLabel = () =>
  useLabelMutation(
    ({ groupId, ...body }: LabelInput & { groupId?: string | null }) =>
      apiRequest<LabelItem>("POST", groupId ? `/api/v1/label-groups/${groupId}/labels` : "/api/v1/labels", {
        body,
      }),
    true,
  );

export const useUpdateLabel = () =>
  useLabelMutation(({ id, ...body }: LabelInput & { id: string }) =>
    apiRequest<LabelItem>("PUT", `/api/v1/labels/${id}`, { body }),
  );

export const useRemoveLabel = () =>
  useLabelMutation((id: string) => apiRequest<void>("DELETE", `/api/v1/labels/${id}`));

/** Cria (sem `id`) ou altera um grupo; o erro aparece no formulário. */
export const useSaveLabelGroup = () =>
  useLabelMutation(
    ({ id, ...body }: LabelGroupInput & { id?: string }) =>
      apiRequest<LabelGroup>(
        id ? "PUT" : "POST",
        id ? `/api/v1/label-groups/${id}` : "/api/v1/label-groups",
        {
          body,
        },
      ),
    true,
  );

export const useRemoveLabelGroup = () =>
  useLabelMutation((id: string) => apiRequest<void>("DELETE", `/api/v1/label-groups/${id}`));
