import { http, HttpResponse } from "msw";
import type { LabelCatalog, LabelGroup, LabelItem } from "@foundation/app-shell/labels/types";
import { fieldError, noContent, problem, unauthenticated } from "@foundation/testing/api";

/**
 * O estado das etiquetas na API de mentira. O app passa o objeto de estado dele (com estes campos),
 * para as provas seguirem mudando `backend.labels` e `backend.me = null` como sempre.
 */
export interface LabelsState {
  /** `null` = sem sessão (as rotas respondem 401). */
  me: unknown;
  labelCatalog: LabelCatalog;
}

/** Um catálogo vazio com os escopos dados (`[{ id: "task", name: "Tarefas" }]`). */
export const emptyLabelCatalog = (scopes: LabelCatalog["scopes"]): LabelCatalog => ({
  scopes,
  groups: [],
  labels: [],
  maxPerItem: 20,
});

const normalize = (name: string) => name.trim().normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();

/** As rotas do catálogo da plataforma (`MapFoundationLabels`): ler, etiquetas, grupos. */
export function labelHandlers(state: LabelsState) {
  const nameTaken = (name: string, groupId: string | null, except?: string) =>
    state.labelCatalog.labels.some(
      (label) =>
        label.groupId === groupId && label.id !== except && normalize(label.name) === normalize(name),
    );
  const taken = () => fieldError("name", "Já existe uma etiqueta com este nome aqui.");
  const create = (body: Pick<LabelItem, "name" | "color">, groupId: string | null) => {
    if (nameTaken(body.name, groupId)) return taken();
    const label: LabelItem = {
      id: crypto.randomUUID(),
      name: body.name.trim(),
      color: body.color,
      groupId,
      usageCount: 0,
    };
    state.labelCatalog.labels.push(label);
    return HttpResponse.json(label);
  };

  return [
    http.get("*/api/v1/labels", () => (state.me ? HttpResponse.json(state.labelCatalog) : unauthenticated())),

    http.post("*/api/v1/labels", async ({ request }) =>
      state.me ? create((await request.json()) as LabelItem, null) : unauthenticated(),
    ),

    http.put("*/api/v1/labels/:id", async ({ params, request }) => {
      if (!state.me) return unauthenticated();
      const label = state.labelCatalog.labels.find((candidate) => candidate.id === params.id);
      if (!label) return problem(404, "labels.not_found", "Etiqueta não encontrada.");
      const body = (await request.json()) as LabelItem;
      if (nameTaken(body.name, label.groupId, label.id)) return taken();
      Object.assign(label, { name: body.name.trim(), color: body.color });
      return HttpResponse.json(label);
    }),

    http.delete("*/api/v1/labels/:id", ({ params }) => {
      if (!state.me) return unauthenticated();
      state.labelCatalog.labels = state.labelCatalog.labels.filter((label) => label.id !== params.id);
      return noContent();
    }),

    http.post("*/api/v1/label-groups/:id/labels", async ({ params, request }) =>
      state.me ? create((await request.json()) as LabelItem, params.id as string) : unauthenticated(),
    ),

    http.post("*/api/v1/label-groups", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const group: LabelGroup = {
        id: crypto.randomUUID(),
        ...((await request.json()) as Omit<LabelGroup, "id">),
      };
      state.labelCatalog.groups.push(group);
      return HttpResponse.json(group);
    }),

    http.put("*/api/v1/label-groups/:id", async ({ params, request }) => {
      if (!state.me) return unauthenticated();
      const group = state.labelCatalog.groups.find((candidate) => candidate.id === params.id);
      if (!group) return problem(404, "labels.group_not_found", "Grupo de etiquetas não encontrado.");
      Object.assign(group, (await request.json()) as Omit<LabelGroup, "id">);
      return HttpResponse.json(group);
    }),

    http.delete("*/api/v1/label-groups/:id", ({ params }) => {
      if (!state.me) return unauthenticated();
      state.labelCatalog.groups = state.labelCatalog.groups.filter((group) => group.id !== params.id);
      state.labelCatalog.labels = state.labelCatalog.labels.filter((label) => label.groupId !== params.id);
      return noContent();
    }),
  ];
}
